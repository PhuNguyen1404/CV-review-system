using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Auth;

/// <summary>Ends the session of a refresh token. Answers the same for every token: nothing is revealed.</summary>
public sealed class LogoutUseCase(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<LogoutUseCase> logger) : IUseCase
{
    public async Task ExecuteAsync(LogoutRequest r, CancellationToken ct)
    {
        var userId = currentUser.Id;
        if (!RefreshTokenCodec.LooksValid(r.RefreshToken))
        {
            return;
        }

        var hash = RefreshTokenCodec.Hash(r.RefreshToken);
        var found = await db.RefreshTokens
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.SessionId)
            .SingleOrDefaultAsync(ct);
        if (found is not { } sessionId)
        {
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            // Only the user's own sessions: someone else's token is treated as an unknown one.
            var session = await db.AuthSessions
                .SingleOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, ct);
            if (session is null)
            {
                return;
            }

            session.Revoke(SessionRevokeReasons.Logout, clock.GetUtcNow());
            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateConcurrencyException) when (attempt == 1)
            {
                // A deliberate exception to leaving exceptions to the handler: a parallel refresh of the same
                // session moved it first. The session is loaded again and revoked once more; a second conflict
                // goes to the handler.
                db.Entry(session).State = EntityState.Detached;
            }
        }

        logger.LogInformation("Session {SessionId} logged out", sessionId);
    }
}
