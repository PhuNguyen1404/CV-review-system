using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CvReview.Api.Auth;
using CvReview.Api.Features.Auth;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CvReview.Api.Tests.Auth;

public sealed class LogoutTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // The tests share one database, so each one has an account of its own.
    private static async Task<string> NewStudentAsync(ApiFactory api)
    {
        var email = $"logout-{Guid.NewGuid():N}@example.edu";
        await api.WithDbAsync(async db =>
        {
            var hasher = api.Services.GetRequiredService<IPasswordHasher<User>>();
            var user = new User(email, "Logout Student", "", UserRole.Student, api.Clock.GetUtcNow());
            user.SetInitialPasswordHash(hasher.HashPassword(user, SeedUsers.Password));
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });
        return email;
    }

    private static async Task<LoginResponse> LoginAsync(ApiFactory api, string email)
    {
        var response = await api.CreateClient()
            .PostAsJsonAsync("/api/auth/login", new { email, password = SeedUsers.Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    private static Task<HttpResponseMessage> RefreshAsync(ApiFactory api, string refreshToken) =>
        api.CreateClient().PostAsJsonAsync("/api/auth/refresh", new { refreshToken });

    private static Task<HttpResponseMessage> LogoutAsync(ApiFactory api, string accessToken, string refreshToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client.PostAsJsonAsync("/api/auth/logout", new { refreshToken });
    }

    private static Task<HttpResponseMessage> LogoutAllAsync(ApiFactory api, string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client.PostAsync("/api/auth/logout-all", null);
    }

    private static Task<HttpResponseMessage> GetMeAsync(ApiFactory api, string accessToken)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client.GetAsync("/api/auth/me");
    }

    // TC-38
    [Fact]
    public async Task Logout_EndsOnlyThatSession_AndItsAccessTokenStopsToo()
    {
        var email = await NewStudentAsync(factory);
        var first = await LoginAsync(factory, email);
        var second = await LoginAsync(factory, email);

        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(factory, first.AccessToken, first.RefreshToken)).StatusCode);

        await ProblemAssert.AssertProblemAsync(
            await RefreshAsync(factory, first.RefreshToken), HttpStatusCode.Unauthorized, "invalid_refresh_token");
        await ProblemAssert.AssertProblemAsync(
            await GetMeAsync(factory, first.AccessToken), HttpStatusCode.Unauthorized, "unauthorized");
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(factory, second.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(factory, second.AccessToken)).StatusCode);
    }

    // TC-38 (called twice with the same token)
    [Fact]
    public async Task Logout_CalledTwiceWithTheSameToken_IsNoContentBothTimes()
    {
        var email = await NewStudentAsync(factory);
        var target = await LoginAsync(factory, email);
        var caller = await LoginAsync(factory, email);

        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(factory, caller.AccessToken, target.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(factory, caller.AccessToken, target.RefreshToken)).StatusCode);
    }

    // TC-39
    [Fact]
    public async Task Logout_WithAnotherUsersRefreshToken_IsNoContentAndChangesNothing()
    {
        var mine = await LoginAsync(factory, await NewStudentAsync(factory));
        var theirs = await LoginAsync(factory, await NewStudentAsync(factory));

        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(factory, mine.AccessToken, theirs.RefreshToken)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(factory, theirs.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(factory, mine.AccessToken)).StatusCode);
    }

    // TC-39 (a token that belongs to no session)
    [Fact]
    public async Task Logout_WithAnUnknownToken_IsNoContent()
    {
        var mine = await LoginAsync(factory, await NewStudentAsync(factory));
        var unknown = RefreshTokenCodec.NewToken();

        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(factory, mine.AccessToken, unknown)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(factory, mine.AccessToken)).StatusCode);
    }

    // TC-40
    [Fact]
    public async Task LogoutAll_EndsEverySessionOfTheUser_AndLoginStillWorks()
    {
        var email = await NewStudentAsync(factory);
        var first = await LoginAsync(factory, email);
        var second = await LoginAsync(factory, email);
        var third = await LoginAsync(factory, email);

        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAllAsync(factory, second.AccessToken)).StatusCode);

        // Checked before any refresh: a refresh would revoke a session left open for the changed auth version.
        await factory.WithDbAsync(async db =>
        {
            var userId = (await db.Users.SingleAsync(u => u.Email == email)).Id;
            var reasons = await db.AuthSessions
                .Where(s => s.UserId == userId)
                .Select(s => s.RevokedReason)
                .ToListAsync();
            Assert.Equal(3, reasons.Count);
            Assert.All(reasons, reason => Assert.Equal(SessionRevokeReasons.LogoutAll, reason));
        });

        foreach (var tokens in new[] { first, second, third })
        {
            await ProblemAssert.AssertProblemAsync(
                await RefreshAsync(factory, tokens.RefreshToken), HttpStatusCode.Unauthorized, "invalid_refresh_token");
            await ProblemAssert.AssertProblemAsync(
                await GetMeAsync(factory, tokens.AccessToken), HttpStatusCode.Unauthorized, "unauthorized");
        }

        var again = await LoginAsync(factory, email);
        Assert.Equal(HttpStatusCode.OK, (await GetMeAsync(factory, again.AccessToken)).StatusCode);
    }
}
