using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CvReview.Api.Auth;
using CvReview.Api.Features.Auth;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace CvReview.Api.Tests.Auth;

public sealed class RefreshTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // The tests share one database, so each one has an account of its own.
    private static async Task<string> NewStudentAsync(ApiFactory api)
    {
        var email = $"refresh-{Guid.NewGuid():N}@example.edu";
        await api.WithDbAsync(async db =>
        {
            var hasher = api.Services.GetRequiredService<IPasswordHasher<User>>();
            var user = new User(email, "Refresh Student", "", UserRole.Student, api.Clock.GetUtcNow());
            user.SetInitialPasswordHash(hasher.HashPassword(user, SeedUsers.Password));
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });
        return email;
    }

    private static async Task<LoginResponse> ReadTokensAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    private static async Task<LoginResponse> LoginAsync(ApiFactory api, string email) =>
        await ReadTokensAsync(await api.CreateClient()
            .PostAsJsonAsync("/api/auth/login", new { email, password = SeedUsers.Password }));

    private static Task<HttpResponseMessage> RefreshAsync(ApiFactory api, string refreshToken) =>
        api.CreateClient().PostAsJsonAsync("/api/auth/refresh", new { refreshToken });

    private static Task<HttpResponseMessage> GetMeAsync(ApiFactory api, string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client.GetAsync("/api/auth/me");
    }

    private static Task AssertInvalidRefreshTokenAsync(HttpResponseMessage response) =>
        ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "invalid_refresh_token");

    private static Guid SessionId(LoginResponse tokens) =>
        Guid.ParseExact(new JsonWebToken(tokens.AccessToken).GetClaim("sid").Value, "D");

    private static async Task<AuthSession> SessionAsync(ApiFactory api, Guid id)
    {
        AuthSession? session = null;
        await api.WithDbAsync(async db =>
            session = await db.AuthSessions.AsNoTracking().Include(s => s.Tokens).SingleAsync(s => s.Id == id));
        return session!;
    }

    private static async Task WithOwnAppAsync(ApiFactory api, Func<Task> test)
    {
        var lifetime = (IAsyncLifetime)api;
        try
        {
            await lifetime.InitializeAsync();
            await test();
        }
        finally
        {
            await lifetime.DisposeAsync();
        }
    }

    // TC-30
    [Fact]
    public async Task Login_StartsASessionAndStoresOnlyTheTokenHash()
    {
        var email = await NewStudentAsync(factory);

        var before = factory.Clock.GetUtcNow();
        var tokens = await LoginAsync(factory, email);
        var after = factory.Clock.GetUtcNow();

        Assert.Equal(43, tokens.RefreshToken.Length);
        Assert.True(RefreshTokenCodec.LooksValid(tokens.RefreshToken));
        Assert.InRange(tokens.ExpiresAt, before.AddMinutes(15), after.AddMinutes(15));
        Assert.InRange(tokens.RefreshExpiresAt, before.AddDays(14), after.AddDays(14));

        await factory.WithDbAsync(async db =>
        {
            var userId = (await db.Users.SingleAsync(u => u.Email == email)).Id;
            var session = await db.AuthSessions.Include(s => s.Tokens).SingleAsync(s => s.UserId == userId);
            Assert.Equal(SessionId(tokens), session.Id);
            Assert.Equal(RefreshTokenCodec.Hash(tokens.RefreshToken), Assert.Single(session.Tokens).TokenHash);

            // Whole rows, so that every column is looked at.
            var rows = await db.Database.SqlQueryRaw<string>(
                """
                SELECT to_jsonb(s)::text AS "Value" FROM auth_sessions AS s
                UNION ALL
                SELECT to_jsonb(t)::text FROM refresh_tokens AS t
                """).ToListAsync();
            Assert.Contains(rows, row => row.Contains(RefreshTokenCodec.Hash(tokens.RefreshToken)));
            Assert.DoesNotContain(rows, row => row.Contains(tokens.RefreshToken));
        });
    }

    // TC-31
    [Fact]
    public async Task Refresh_ReturnsANewPairOfTheSameSession()
    {
        var first = await LoginAsync(factory, await NewStudentAsync(factory));

        var second = await ReadTokensAsync(await RefreshAsync(factory, first.RefreshToken));

        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.Equal(SessionId(first), SessionId(second));
        Assert.Equal(first.RefreshExpiresAt, second.RefreshExpiresAt);
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(factory, second.AccessToken)).StatusCode);
        await ReadTokensAsync(await RefreshAsync(factory, second.RefreshToken));
    }

    // TC-32
    [Fact]
    public async Task ReusedToken_RevokesTheWholeSession()
    {
        var first = await LoginAsync(factory, await NewStudentAsync(factory));
        var second = await ReadTokensAsync(await RefreshAsync(factory, first.RefreshToken));

        await AssertInvalidRefreshTokenAsync(await RefreshAsync(factory, first.RefreshToken));
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(factory, second.RefreshToken));

        var session = await SessionAsync(factory, SessionId(first));
        Assert.Equal(SessionRevokeReasons.ReuseDetected, session.RevokedReason);
        await ProblemAssert.AssertProblemAsync(
            await GetMeAsync(factory, second.AccessToken), HttpStatusCode.Unauthorized, "unauthorized");
    }

    // TC-33
    [Fact]
    public async Task AfterTheAbsoluteExpiry_RefreshIsRefused()
    {
        // Its own app: the clock is advanced.
        var api = new ApiFactory();
        await WithOwnAppAsync(api, async () =>
        {
            var tokens = await LoginAsync(api, await NewStudentAsync(api));
            tokens = await ReadTokensAsync(await RefreshAsync(api, tokens.RefreshToken));
            tokens = await ReadTokensAsync(await RefreshAsync(api, tokens.RefreshToken));

            api.Clock.Advance(TimeSpan.FromDays(14));

            await AssertInvalidRefreshTokenAsync(await RefreshAsync(api, tokens.RefreshToken));
            Assert.Null((await SessionAsync(api, SessionId(tokens))).RevokedAt);
        });
    }

    // TC-34
    [Fact]
    public async Task MalformedOrUnknownToken_IsRefused()
    {
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(factory, "abc"));
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(factory, RefreshTokenCodec.NewToken()));

        var missing = await factory.CreateClient().PostAsJsonAsync("/api/auth/refresh", new { });
        await ProblemAssert.AssertProblemAsync(missing, HttpStatusCode.BadRequest, "validation_failed");
    }

    // TC-35
    [Theory]
    [InlineData("role")]
    [InlineData("deactivate")]
    public async Task ChangedAccount_RefreshIsRefusedAndTheSessionRevoked(string change)
    {
        var email = await NewStudentAsync(factory);
        var tokens = await LoginAsync(factory, email);
        await factory.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Email == email);
            if (change == "role")
            {
                user.ChangeRole(UserRole.Dean);
            }
            else
            {
                user.Deactivate();
            }

            await db.SaveChangesAsync();
        });

        await AssertInvalidRefreshTokenAsync(await RefreshAsync(factory, tokens.RefreshToken));

        var session = await SessionAsync(factory, SessionId(tokens));
        Assert.Equal(SessionRevokeReasons.AuthStateChanged, session.RevokedReason);
        Assert.Null(Assert.Single(session.Tokens).ConsumedAt);
    }

    // TC-36
    [Fact]
    public async Task ParallelRefreshesOfOneToken_OneWinsAndTheSessionStays()
    {
        var api = new SaveGateFactory();
        await WithOwnAppAsync(api, async () =>
        {
            var tokens = await LoginAsync(api, await NewStudentAsync(api));

            // Both requests have read the session before either writes it.
            api.Gate.Arm();
            var responses = await Task.WhenAll(
                RefreshAsync(api, tokens.RefreshToken),
                RefreshAsync(api, tokens.RefreshToken));

            Assert.Equal(2, api.Gate.Arrived);
            var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            await AssertInvalidRefreshTokenAsync(Assert.Single(responses, r => r != winner));
            var session = await SessionAsync(api, SessionId(tokens));
            Assert.Null(session.RevokedAt);
            Assert.Equal(2, session.Tokens.Count);
            var next = await ReadTokensAsync(winner);
            await ReadTokensAsync(await RefreshAsync(api, next.RefreshToken));
        });
    }

    // TC-37
    [Fact]
    public async Task RevokedSession_ItsAccessTokenIsRefused()
    {
        var tokens = await LoginAsync(factory, await NewStudentAsync(factory));
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(factory, tokens.AccessToken)).StatusCode);

        var sessionId = SessionId(tokens);
        await factory.WithDbAsync(async db =>
        {
            var session = await db.AuthSessions.SingleAsync(s => s.Id == sessionId);
            session.Revoke(SessionRevokeReasons.Logout, factory.Clock.GetUtcNow());
            await db.SaveChangesAsync();
        });

        await ProblemAssert.AssertProblemAsync(
            await GetMeAsync(factory, tokens.AccessToken), HttpStatusCode.Unauthorized, "unauthorized");
    }

    // TC-42
    [Fact]
    public async Task RefreshOverTheLimit_Is429()
    {
        var api = new LowRefreshLimitFactory();
        await WithOwnAppAsync(api, async () =>
        {
            var tokens = await LoginAsync(api, await NewStudentAsync(api));
            for (var i = 0; i < 3; i++)
            {
                tokens = await ReadTokensAsync(await RefreshAsync(api, tokens.RefreshToken));
            }

            var response = await RefreshAsync(api, tokens.RefreshToken);

            await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.TooManyRequests, "rate_limited");
            Assert.Equal(TimeSpan.FromSeconds(60), response.Headers.RetryAfter?.Delta);
        });
    }

    private sealed class LowRefreshLimitFactory : ApiFactory
    {
        protected override IDictionary<string, string?> ExtraSettings =>
            new Dictionary<string, string?> { ["RateLimiting:RefreshPermitPerMinute"] = "3" };
    }

    private sealed class SaveGateFactory : ApiFactory
    {
        public SaveGate Gate { get; } = new();

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddSingleton<IInterceptor>(Gate);
    }

    /// <summary>Once armed, holds every save back until two of them have arrived.</summary>
    private sealed class SaveGate : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _armed;
        private int _arrived;

        public int Arrived => _arrived;

        public void Arm() => _armed = true;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (_armed)
            {
                if (Interlocked.Increment(ref _arrived) == 2)
                {
                    _open.SetResult();
                }

                await _open.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }

            return result;
        }
    }
}
