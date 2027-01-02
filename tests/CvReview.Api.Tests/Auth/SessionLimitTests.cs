using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CvReview.Api.Features.Auth;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace CvReview.Api.Tests.Auth;

// A fixture of its own: the sessions of student1 are counted exactly.
public sealed class SessionLimitTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<LoginResponse> LoginAsync(ApiFactory api, string email)
    {
        var response = await api.CreateClient()
            .PostAsJsonAsync("/api/auth/login", new { email, password = SeedUsers.Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    private static async Task<HttpStatusCode> GetMeStatusAsync(ApiFactory api, LoginResponse tokens)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return (await client.GetAsync("/api/auth/me")).StatusCode;
    }

    private static Guid SessionId(LoginResponse tokens) =>
        Guid.ParseExact(new JsonWebToken(tokens.AccessToken).GetClaim("sid").Value, "D");

    private static async Task<List<AuthSession>> SessionsOfAsync(ApiFactory api, string email)
    {
        var sessions = new List<AuthSession>();
        await api.WithDbAsync(async db =>
        {
            var userId = (await db.Users.SingleAsync(u => u.Email == email)).Id;
            sessions = await db.AuthSessions.AsNoTracking().Where(s => s.UserId == userId).ToListAsync();
        });
        return sessions;
    }

    // TC-41
    [Fact]
    public async Task EleventhLogin_RevokesTheOldestSession()
    {
        var logins = new List<LoginResponse>();
        for (var i = 0; i < 11; i++)
        {
            logins.Add(await LoginAsync(factory, SeedUsers.Student1));
        }

        var sessions = await SessionsOfAsync(factory, SeedUsers.Student1);
        Assert.Equal(11, sessions.Count);
        var revoked = Assert.Single(sessions, s => s.RevokedAt is not null);
        Assert.Equal(SessionId(logins[0]), revoked.Id);
        Assert.Equal(SessionRevokeReasons.SessionLimit, revoked.RevokedReason);

        var refused = await factory.CreateClient()
            .PostAsJsonAsync("/api/auth/refresh", new { refreshToken = logins[0].RefreshToken });
        await ProblemAssert.AssertProblemAsync(refused, HttpStatusCode.Unauthorized, "invalid_refresh_token");
        Assert.Equal(HttpStatusCode.Unauthorized, await GetMeStatusAsync(factory, logins[0]));
        foreach (var login in logins.Skip(1))
        {
            Assert.Equal(HttpStatusCode.OK, await GetMeStatusAsync(factory, login));
        }
    }

    [Fact]
    public async Task OldestSessionChangedDuringLogin_IsStillRevokedAndTheNewOneSaved()
    {
        var api = new ConflictingFactory(maxSessions: 1);
        var lifetime = (IAsyncLifetime)api;
        try
        {
            await lifetime.InitializeAsync();
            var first = await LoginAsync(api, SeedUsers.Student2);
            api.Conflicts.SessionToTouch = SessionId(first);

            var second = await LoginAsync(api, SeedUsers.Student2);

            Assert.Equal(1, api.Conflicts.Count);
            var sessions = await SessionsOfAsync(api, SeedUsers.Student2);
            Assert.Equal(2, sessions.Count);
            Assert.Equal(
                SessionRevokeReasons.SessionLimit,
                Assert.Single(sessions, s => s.Id == SessionId(first)).RevokedReason);
            Assert.Equal(HttpStatusCode.OK, await GetMeStatusAsync(api, second));
        }
        finally
        {
            await lifetime.DisposeAsync();
        }
    }

    [Fact]
    public async Task UserRowThatKeepsMoving_DoesNotStopTheSessionFromBeingSaved()
    {
        var api = new ConflictingFactory(maxSessions: 10);
        var lifetime = (IAsyncLifetime)api;
        try
        {
            await lifetime.InitializeAsync();
            var wrong = await api.CreateClient().PostAsJsonAsync(
                "/api/auth/login", new { email = SeedUsers.Student2, password = "not-the-password" });
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
            api.Conflicts.TouchUsers = true;

            var tokens = await LoginAsync(api, SeedUsers.Student2);

            // Every attempt that wrote the reset conflicted; the last one left it out.
            Assert.Equal(4, api.Conflicts.Count);
            Assert.Equal(HttpStatusCode.OK, await GetMeStatusAsync(api, tokens));
        }
        finally
        {
            await lifetime.DisposeAsync();
        }
    }

    private sealed class ConflictingFactory(int maxSessions) : ApiFactory
    {
        public ConflictInterceptor Conflicts { get; } = new();

        protected override IDictionary<string, string?> ExtraSettings => new Dictionary<string, string?>
        {
            ["Auth:Sessions:MaxActiveSessionsPerUser"] =
                maxSessions.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddSingleton<IInterceptor>(Conflicts);
    }

    /// <summary>Changes a row just before it is saved, as a parallel request would: its xmin moves.</summary>
    private sealed class ConflictInterceptor : SaveChangesInterceptor
    {
        public Guid? SessionToTouch { get; set; }

        public bool TouchUsers { get; set; }

        public int Count { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var context = eventData.Context!;
            if (SessionToTouch is { } sessionId
                && context.ChangeTracker.Entries<AuthSession>().Any(e => e.State == EntityState.Modified))
            {
                SessionToTouch = null;
                Count++;
                await context.Database.ExecuteSqlAsync(
                    $"UPDATE auth_sessions SET last_refreshed_at = now() WHERE id = {sessionId}", cancellationToken);
            }

            if (TouchUsers
                && context.ChangeTracker.Entries<User>().SingleOrDefault(e => e.State == EntityState.Modified)
                    is { } user)
            {
                Count++;
                var userId = user.Entity.Id;
                await context.Database.ExecuteSqlAsync(
                    $"UPDATE users SET full_name = full_name WHERE id = {userId}", cancellationToken);
            }

            return result;
        }
    }
}
