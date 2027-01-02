using CvReview.Api.Data;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Auth;

public sealed class DatabaseAuthTokenStateValidator(AppDbContext db) : IAuthTokenStateValidator
{
    public async Task<bool> IsCurrentAsync(long userId, UserRole role, long authVersion, CancellationToken ct)
    {
        // Read live state on each token so account changes revoke access immediately.
        var state = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new { user.IsActive, user.Role, user.AuthVersion })
            .SingleOrDefaultAsync(ct);

        return state is { IsActive: true }
            && state.Role == role
            && state.AuthVersion == authVersion;
    }
}
