using CvReview.Api.Data;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Auth;

public sealed class DatabaseAuthTokenStateValidator(AppDbContext db, TimeProvider clock) : IAuthTokenStateValidator
{
    public async Task<bool> IsCurrentAsync(
        long userId, UserRole role, long authVersion, Guid sessionId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();

        // Read live state on each token so account changes and revoked sessions end access immediately.
        var state = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new
            {
                user.IsActive,
                user.Role,
                user.AuthVersion,
                HasSession = db.AuthSessions.Any(s =>
                    s.Id == sessionId && s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now),
            })
            .SingleOrDefaultAsync(ct);

        return state is { IsActive: true, HasSession: true }
            && state.Role == role
            && state.AuthVersion == authVersion;
    }
}
