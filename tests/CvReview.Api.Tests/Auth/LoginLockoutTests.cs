using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CvReview.Api.Features.Auth;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CvReview.Api.Tests.Auth;

public sealed class LoginLockoutTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string WrongPassword = "not-the-password";
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new { email, password });

    // The tests share one database, so each one that counts failures has an account of its own.
    private static async Task<string> NewStudentAsync(ApiFactory api)
    {
        var email = $"lockout-{Guid.NewGuid():N}@example.edu";
        await api.WithDbAsync(async db =>
        {
            var hasher = api.Services.GetRequiredService<IPasswordHasher<User>>();
            var user = new User(email, "Lockout Student", "", UserRole.Student, api.Clock.GetUtcNow());
            user.SetInitialPasswordHash(hasher.HashPassword(user, SeedUsers.Password));
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });
        return email;
    }

    private static async Task<User> UserAsync(ApiFactory api, string email)
    {
        User? user = null;
        await api.WithDbAsync(async db => user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == email));
        return user!;
    }

    private static async Task<JsonNode> AssertRefusedAsync(HttpResponseMessage response)
    {
        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "invalid_credentials");
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        Assert.True(body.Remove("traceId"));
        return body;
    }

    private static async Task<JsonNode> FailAsync(HttpClient client, string email, int times)
    {
        JsonNode? body = null;
        for (var i = 0; i < times; i++)
        {
            body = await AssertRefusedAsync(await LoginAsync(client, email, WrongPassword));
        }

        return body!;
    }

    [Fact]
    public async Task FiveWrongPasswords_LockTheAccountWithTheSameResponse()
    {
        var email = await NewStudentAsync(factory);
        var client = factory.CreateClient();
        var wrongBody = await FailAsync(client, email, 4);

        var before = factory.Clock.GetUtcNow();
        await FailAsync(client, email, 1);
        var after = factory.Clock.GetUtcNow();
        var lockedBody = await AssertRefusedAsync(await LoginAsync(client, email, SeedUsers.Password));

        Assert.True(JsonNode.DeepEquals(wrongBody, lockedBody));
        var user = await UserAsync(factory, email);
        Assert.NotNull(user.LockedUntil);
        Assert.InRange(user.LockedUntil.Value, before + LockoutDuration, after + LockoutDuration);
    }

    [Fact]
    public async Task ExpiredLockout_LetsTheCorrectPasswordInAndClearsTheState()
    {
        // Its own app: a token issued after the clock is advanced is not valid yet for the other tests.
        var api = new ApiFactory();
        var lifetime = (IAsyncLifetime)api;
        try
        {
            await lifetime.InitializeAsync();
            var email = await NewStudentAsync(api);
            var client = api.CreateClient();
            await FailAsync(client, email, 5);

            api.Clock.Advance(LockoutDuration + TimeSpan.FromSeconds(1));
            var response = await LoginAsync(client, email, SeedUsers.Password);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
            Assert.NotEmpty(body!.AccessToken);
            var user = await UserAsync(api, email);
            Assert.Equal(0, user.FailedLoginCount);
            Assert.Null(user.FirstFailedLoginAt);
            Assert.Null(user.LockedUntil);
        }
        finally
        {
            await lifetime.DisposeAsync();
        }
    }

    [Fact]
    public async Task CorrectPassword_ResetsTheCount()
    {
        var email = await NewStudentAsync(factory);
        var client = factory.CreateClient();

        for (var round = 0; round < 2; round++)
        {
            await FailAsync(client, email, 4);
            var response = await LoginAsync(client, email, SeedUsers.Password);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task UnknownEmail_IsRefusedLikeAWrongPasswordAndCreatesNoUser()
    {
        var client = factory.CreateClient();
        var wrongBody = await FailAsync(client, await NewStudentAsync(factory), 1);
        var usersBefore = 0;
        await factory.WithDbAsync(async db => usersBefore = await db.Users.CountAsync());

        for (var i = 0; i < 10; i++)
        {
            var body = await AssertRefusedAsync(await LoginAsync(client, "ghost@example.edu", WrongPassword));
            Assert.True(JsonNode.DeepEquals(wrongBody, body));
        }

        var usersAfter = 0;
        await factory.WithDbAsync(async db => usersAfter = await db.Users.CountAsync());
        Assert.Equal(usersBefore, usersAfter);
    }

    [Fact]
    public async Task InactiveAccount_IsRefusedAndNothingIsCounted()
    {
        async Task ChangeStudent2Async(Action<User> change) => await factory.WithDbAsync(async db =>
        {
            change(await db.Users.SingleAsync(u => u.Email == SeedUsers.Student2));
            await db.SaveChangesAsync();
        });

        await ChangeStudent2Async(u => u.Deactivate());
        try
        {
            var client = factory.CreateClient();
            for (var i = 0; i < 6; i++)
            {
                await AssertRefusedAsync(await LoginAsync(client, SeedUsers.Student2, SeedUsers.Password));
            }

            // A wrong password on a disabled account is not counted either.
            await FailAsync(client, SeedUsers.Student2, 1);

            var user = await UserAsync(factory, SeedUsers.Student2);
            Assert.Equal(0, user.FailedLoginCount);
            Assert.Null(user.LockedUntil);
        }
        finally
        {
            await ChangeStudent2Async(u => u.Activate());
        }
    }

    [Fact]
    public async Task ParallelWrongPasswords_AreAllCounted()
    {
        var email = await NewStudentAsync(factory);
        var clients = Enumerable.Range(0, 5).Select(_ => factory.CreateClient()).ToArray();

        var responses = await Task.WhenAll(clients.Select(c => LoginAsync(c, email, WrongPassword)));

        foreach (var response in responses)
        {
            await AssertRefusedAsync(response);
        }

        Assert.NotNull((await UserAsync(factory, email)).LockedUntil);
        await AssertRefusedAsync(await LoginAsync(clients[0], email, SeedUsers.Password));
    }

    [Fact]
    public async Task Lockout_DoesNotCutTheSessionAlreadyOpen()
    {
        var email = await NewStudentAsync(factory);
        var signedIn = await factory.LoginAsAsync(email);

        await FailAsync(factory.CreateClient(), email, 5);

        Assert.NotNull((await UserAsync(factory, email)).LockedUntil);
        var response = await signedIn.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
