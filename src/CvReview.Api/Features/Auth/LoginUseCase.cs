using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
// ASP.NET Identity has a LockoutOptions of its own.
using LockoutOptions = CvReview.Api.Auth.LockoutOptions;

namespace CvReview.Api.Features.Auth;

public sealed class LoginUseCase(
    AppDbContext db,
    IPasswordHasher<User> hasher,
    SessionIssuer issuer,
    IOptions<LockoutOptions> lockout,
    TimeProvider clock,
    ILogger<LoginUseCase> logger) : IUseCase
{
    private const int MaxSaveAttempts = 5;

    // Verified against when the email is unknown, so both failures cost the same time (BE-5).
    private static readonly string DummyHash =
        new PasswordHasher<User>().HashPassword(null!, Guid.NewGuid().ToString());

    public async Task<LoginResponse> ExecuteAsync(LoginRequest r, CancellationToken ct)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, ct);

        // Always verified, even when the answer is already known: every refusal costs the same time.
        var result = hasher.VerifyHashedPassword(user!, user?.PasswordHash ?? DummyHash, r.Password);
        if (user is null || !user.IsActive)
        {
            logger.LogInformation("Login failed");
            throw InvalidCredentials();
        }

        var now = clock.GetUtcNow();
        if (user.IsLockedOut(now))
        {
            logger.LogInformation("Login refused for locked user {UserId}", user.Id);
            throw InvalidCredentials();
        }

        if (result == PasswordVerificationResult.Failed)
        {
            await RecordFailureAsync(user, now, ct);
            logger.LogInformation("Login failed");
            throw InvalidCredentials();
        }

        if (NeedsReset(user))
        {
            user.RecordSuccessfulLogin();
        }

        // Saved below, together with the reset.
        var response = await issuer.StartAsync(user, ct);
        var saved = await SaveWithRetryAsync(
            user,
            (u, nextIsLast) =>
            {
                // The reset is left out of the last attempt: parallel failures on the account must not keep the
                // session from being saved.
                if (!nextIsLast && NeedsReset(u))
                {
                    u.RecordSuccessfulLogin();
                }

                // The new session still has to be written.
                return true;
            },
            ct);

        // Tokens of a session that was not saved would be refused on first use.
        if (!saved)
        {
            throw new ApiException(
                StatusCodes.Status409Conflict,
                ApiErrorCodes.ConcurrencyConflict,
                "The login collided with other requests. Try again.");
        }

        logger.LogInformation("Login succeeded for user {UserId}", user.Id);
        return response;
    }

    // One exception for every refusal, so the response does not tell which check failed.
    private static ApiException InvalidCredentials() => new(
        StatusCodes.Status401Unauthorized,
        ApiErrorCodes.InvalidCredentials,
        "Email or password is incorrect.");

    private static bool NeedsReset(User user) =>
        user.FailedLoginCount != 0 || user.FirstFailedLoginAt is not null || user.LockedUntil is not null;

    private async Task RecordFailureAsync(User user, DateTimeOffset now, CancellationToken ct)
    {
        var policy = lockout.Value.ToPolicy();
        var lockedNow = user.RecordFailedLogin(now, policy);
        var saved = await SaveWithRetryAsync(
            user,
            (u, _) =>
            {
                // Another request locked the account first: nothing left to count.
                if (u.IsLockedOut(now))
                {
                    lockedNow = false;
                    return false;
                }

                lockedNow = u.RecordFailedLogin(now, policy);
                return true;
            },
            ct);

        if (saved && lockedNow)
        {
            logger.LogWarning("Account locked for user {UserId} until {LockedUntil}", user.Id, user.LockedUntil);
        }
    }

    // A deliberate exception to "one SaveChanges per use case" and to leaving exceptions to the handler:
    // parallel logins of one account conflict on xmin, and a wrong password must not go uncounted for that.
    // Each conflict reloads the rows that moved and applies the change again: to the user through reapply, which
    // returns false when there is nothing left to write, and to a session being revoked for the session limit.
    // False only when every attempt conflicted and nothing was saved.
    private async Task<bool> SaveWithRetryAsync(User user, Func<User, bool, bool> reapply, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxSaveAttempts; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(ct);
                return true;
            }
            catch (DbUpdateConcurrencyException conflict) when (attempt < MaxSaveAttempts)
            {
                foreach (var entry in conflict.Entries)
                {
                    await entry.ReloadAsync(ct);
                    if (entry.Entity is AuthSession session)
                    {
                        // Keeps the first reason if the other request revoked it.
                        session.Revoke(SessionRevokeReasons.SessionLimit, clock.GetUtcNow());
                    }
                    else if (entry.Entity == user && !reapply(user, attempt == MaxSaveAttempts - 1))
                    {
                        return true;
                    }
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                break;
            }
        }

        logger.LogWarning("Could not record login state for user {UserId}", user.Id);
        return false;
    }
}

public sealed class GetCurrentUserUseCase(AppDbContext db, ICurrentUser currentUser) : IUseCase
{
    public async Task<MeResponse> ExecuteAsync(CancellationToken ct)
    {
        var id = currentUser.Id;

        // Reading the role rejects a token that carries an unknown one (C-17).
        _ = currentUser.Role;

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new ApiException(
                StatusCodes.Status401Unauthorized, ApiErrorCodes.Unauthorized, "The user no longer exists.");

        return new MeResponse(user.Id, user.FullName, user.Role.ToString());
    }
}
