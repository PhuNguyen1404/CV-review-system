using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Auth;

public sealed class LoginUseCase(
    AppDbContext db,
    IPasswordHasher<User> hasher,
    JwtTokenService tokens,
    ILogger<LoginUseCase> logger) : IUseCase
{
    // Verified against when the email is unknown, so both failures cost the same time (BE-5).
    private static readonly string DummyHash =
        new PasswordHasher<User>().HashPassword(null!, Guid.NewGuid().ToString());

    public async Task<LoginResponse> ExecuteAsync(LoginRequest r, CancellationToken ct)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == email, ct);

        var result = hasher.VerifyHashedPassword(user!, user?.PasswordHash ?? DummyHash, r.Password);
        if (user is null || !user.IsActive || result == PasswordVerificationResult.Failed)
        {
            logger.LogInformation("Login failed");
            throw new ApiException(
                StatusCodes.Status401Unauthorized,
                ApiErrorCodes.InvalidCredentials,
                "Email or password is incorrect.");
        }

        var access = tokens.Create(user.Id, user.Role, user.AuthVersion);
        logger.LogInformation("Login succeeded for user {UserId}", user.Id);
        return new LoginResponse(access.Token, access.ExpiresAt);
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
