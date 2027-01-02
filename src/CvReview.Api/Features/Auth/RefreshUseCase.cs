using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Auth;

/// <summary>Exchanges a refresh token for a new pair of tokens.</summary>
public sealed class RefreshUseCase(
    AppDbContext db,
    JwtTokenService tokens,
    TimeProvider clock,
    ILogger<RefreshUseCase> logger) : IUseCase
{
    public async Task<LoginResponse> ExecuteAsync(RefreshRequest r, CancellationToken ct)
    {
        if (!RefreshTokenCodec.LooksValid(r.RefreshToken))
        {
            throw InvalidRefreshToken();
        }

        var hash = RefreshTokenCodec.Hash(r.RefreshToken);
        var sessionId = await db.RefreshTokens
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.SessionId)
            .SingleOrDefaultAsync(ct)
            ?? throw InvalidRefreshToken();
        var session = await db.AuthSessions.Include(s => s.Tokens).SingleAsync(s => s.Id == sessionId, ct);
        var user = await db.Users.SingleAsync(u => u.Id == session.UserId, ct);

        var now = clock.GetUtcNow();
        RotationResult? rotation = null;
        LoginResponse? response = null;
        if (session.IsUsable(now) && (!user.IsActive || user.AuthVersion != session.AuthVersion))
        {
            session.Revoke(SessionRevokeReasons.AuthStateChanged, now);
        }
        else
        {
            var refreshToken = RefreshTokenCodec.NewToken();
            rotation = session.Rotate(hash, RefreshTokenCodec.Hash(refreshToken), now);
            if (rotation == RotationResult.Unusable)
            {
                throw InvalidRefreshToken();
            }

            if (rotation == RotationResult.Rotated)
            {
                var access = tokens.Create(user.Id, user.Role, session.AuthVersion, session.Id);
                response = new LoginResponse(access.Token, access.ExpiresAt, refreshToken, session.ExpiresAt);
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A deliberate exception to leaving exceptions to the handler: another request changed the session
            // after this one read it, typically a refresh with the same token that read it at the same time. This
            // one is refused and nothing of it is written, so the tokens the winner got keep working. A revocation
            // this request meant to write (reuse, changed account) is lost with it until the next attempt.
            logger.LogInformation(
                "Refresh lost a concurrent update of session {SessionId} of user {UserId}", session.Id, user.Id);
            throw InvalidRefreshToken();
        }

        if (response is not null)
        {
            logger.LogInformation("Refreshed session {SessionId} of user {UserId}", session.Id, user.Id);
            return response;
        }

        if (rotation == RotationResult.ReuseDetected)
        {
            logger.LogWarning("Refresh token reuse detected for session {SessionId}", session.Id);
        }
        else
        {
            logger.LogInformation(
                "Revoked session {SessionId}: the account of user {UserId} changed", session.Id, user.Id);
        }

        throw InvalidRefreshToken();
    }

    // One exception for every refusal, so the response does not tell which check failed.
    private static ApiException InvalidRefreshToken() => new(
        StatusCodes.Status401Unauthorized,
        ApiErrorCodes.InvalidRefreshToken,
        "The refresh token is invalid or expired.");
}
