using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Auth;

/// <summary>Ends every session of the current user. The access tokens stop working with the auth version.</summary>
public sealed class LogoutAllUseCase(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<LogoutAllUseCase> logger) : IUseCase
{
    public async Task ExecuteAsync(CancellationToken ct)
    {
        var userId = currentUser.Id;
        var now = clock.GetUtcNow();

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new ApiException(
                StatusCodes.Status401Unauthorized, ApiErrorCodes.Unauthorized, "The user no longer exists.");

        // Sessions still usable; the cap on active sessions keeps this list short.
        var sessions = await db.AuthSessions
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .ToListAsync(ct);

        user.SignOutEverywhere();
        foreach (var session in sessions)
        {
            session.Revoke(SessionRevokeReasons.LogoutAll, now);
        }

        // A conflict goes to the handler as 409: the whole transaction rolls back, the auth version included, so
        // nothing is revoked and the client learns that the logout did not happen.
        await db.SaveChangesAsync(ct);

        logger.LogInformation("All sessions revoked for user {UserId}", userId);
    }
}
