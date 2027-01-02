using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
// ASP.NET Core has a SessionOptions of its own.
using SessionOptions = CvReview.Api.Auth.SessionOptions;

namespace CvReview.Api.Features.Auth;

public sealed class SessionIssuer(
    AppDbContext db,
    JwtTokenService tokens,
    IOptions<SessionOptions> options,
    TimeProvider clock) : IUseCase
{
    /// <summary>
    /// Adds a new session of the user to the context and returns its tokens. The caller saves: the tokens are
    /// worth nothing until it has.
    /// </summary>
    public async Task<LoginResponse> StartAsync(User user, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var userId = user.Id;
        var usable = await db.AuthSessions
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderBy(s => s.CreatedAt)
            .ThenBy(s => s.Id)
            .ToListAsync(ct);

        // Room for the new one: the oldest go first.
        var excess = usable.Count - options.Value.MaxActiveSessionsPerUser + 1;
        foreach (var oldest in usable.Take(Math.Max(0, excess)))
        {
            oldest.Revoke(SessionRevokeReasons.SessionLimit, now);
        }

        var refreshToken = RefreshTokenCodec.NewToken();
        var session = AuthSession.Start(
            userId,
            user.AuthVersion,
            now,
            TimeSpan.FromDays(options.Value.RefreshTokenDays),
            RefreshTokenCodec.Hash(refreshToken));
        db.AuthSessions.Add(session);

        var access = tokens.Create(userId, user.Role, user.AuthVersion, session.Id);
        return new LoginResponse(access.Token, access.ExpiresAt, refreshToken, session.ExpiresAt);
    }
}
