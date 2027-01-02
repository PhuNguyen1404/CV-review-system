using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CvReview.Api.Tests.Data;

public sealed class AuthSessionPersistenceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    private static string NewHash() => RefreshTokenCodec.Hash(RefreshTokenCodec.NewToken());

    private static Task<long> StudentIdAsync(AppDbContext db) =>
        db.Users.Where(u => u.Email == SeedUsers.Student1).Select(u => u.Id).SingleAsync();

    private static Task<AuthSession> LoadAsync(AppDbContext db, Guid id) =>
        db.AuthSessions.Include(s => s.Tokens).SingleAsync(s => s.Id == id);

    [Fact]
    public async Task Session_RoundTripsWithItsTokens_AndRotationMovesTheVersion()
    {
        var (first, second, third) = (NewHash(), NewHash(), NewHash());
        var startedAt = factory.Clock.GetUtcNow();
        var rotatedAt = factory.Clock.GetUtcNow();
        AuthSession saved = null!;
        await factory.WithDbAsync(async db =>
        {
            saved = AuthSession.Start(await StudentIdAsync(db), 3, startedAt, Lifetime, first);
            saved.Rotate(first, second, rotatedAt);
            db.AuthSessions.Add(saved);
            await db.SaveChangesAsync();
        });

        var versionBefore = 0u;
        var rotatedAgainAt = factory.Clock.GetUtcNow();
        await factory.WithDbAsync(async db =>
        {
            var stored = await LoadAsync(db, saved.Id);

            Assert.Equal(saved.UserId, stored.UserId);
            Assert.Equal(3, stored.AuthVersion);
            Assert.Equal(startedAt, stored.CreatedAt);
            Assert.Equal(startedAt + Lifetime, stored.ExpiresAt);
            Assert.Equal(rotatedAt, stored.LastRefreshedAt);
            Assert.Null(stored.RevokedAt);
            Assert.Null(stored.RevokedReason);
            Assert.True(stored.Version > 0);

            Assert.Equal(2, stored.Tokens.Count);
            Assert.All(stored.Tokens, token => Assert.True(token.Id > 0));
            Assert.All(stored.Tokens, token => Assert.Equal(saved.Id, token.SessionId));
            var used = stored.Tokens.Single(t => t.TokenHash == first);
            Assert.Equal(startedAt, used.CreatedAt);
            Assert.Equal(rotatedAt, used.ConsumedAt);
            var unused = stored.Tokens.Single(t => t.TokenHash == second);
            Assert.Equal(rotatedAt, unused.CreatedAt);
            Assert.Null(unused.ConsumedAt);

            versionBefore = stored.Version;
            Assert.Equal(RotationResult.Rotated, stored.Rotate(second, third, rotatedAgainAt));
            await db.SaveChangesAsync();
        });

        var revokedAt = factory.Clock.GetUtcNow();
        await factory.WithDbAsync(async db =>
        {
            var stored = await LoadAsync(db, saved.Id);

            Assert.NotEqual(versionBefore, stored.Version);
            Assert.Equal(3, stored.Tokens.Count);
            Assert.Equal(rotatedAgainAt, stored.Tokens.Single(t => t.TokenHash == second).ConsumedAt);
            Assert.Null(stored.Tokens.Single(t => t.TokenHash == third).ConsumedAt);

            stored.Revoke(SessionRevokeReasons.AuthStateChanged, revokedAt);
            await db.SaveChangesAsync();
        });

        await factory.WithDbAsync(async db =>
        {
            var stored = await LoadAsync(db, saved.Id);

            Assert.Equal(revokedAt, stored.RevokedAt);
            Assert.Equal(SessionRevokeReasons.AuthStateChanged, stored.RevokedReason);
        });
    }

    [Fact]
    public async Task SecondToken_WithTheSameHash_IsRejectedByTheDatabase()
    {
        var hash = NewHash();
        await factory.WithDbAsync(async db =>
        {
            var studentId = await StudentIdAsync(db);
            var now = factory.Clock.GetUtcNow();
            db.AuthSessions.Add(AuthSession.Start(studentId, 0, now, Lifetime, hash));
            await db.SaveChangesAsync();

            db.AuthSessions.Add(AuthSession.Start(studentId, 0, now, Lifetime, hash));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

            Assert.Equal("23505", ((PostgresException)error.InnerException!).SqlState);
        });
    }
}
