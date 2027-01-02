using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CvReview.Api.Auth;
using CvReview.Api.Features.Auth;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CvReview.Api.Tests.Auth;

public sealed class LoginTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private static JwtOptions TestJwtOptions(string signingKey = ApiFactory.SigningKey) => new()
    {
        Issuer = "cvreview",
        Audience = "cvreview-api",
        SigningKey = signingKey,
        AccessTokenMinutes = 60,
    };

    // A usable session of student1, so that a hand-made token is refused only for what its test breaks.
    private async Task<Guid> SessionIdAsync()
    {
        var response = await LoginAsync(factory.CreateClient(), SeedUsers.Student1, SeedUsers.Password);
        var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
        return Guid.ParseExact(new JsonWebToken(body!.AccessToken).GetClaim("sid").Value, "D");
    }

    private async Task<long> StudentIdAsync()
    {
        long id = 0;
        await factory.WithDbAsync(async db => id = (await db.Users.SingleAsync(u => u.Email == SeedUsers.Student1)).Id);
        return id;
    }

    private async Task<HttpResponseMessage> GetMeAsync(string? token)
    {
        var client = factory.CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.GetAsync("/api/auth/me");
    }

    [Theory]
    [InlineData(SeedUsers.Student1)]
    [InlineData("  Student1@Example.EDU ")]
    public async Task CorrectCredentials_ReturnTokenThatExpiresInAQuarterHour(string email)
    {
        // Stopped for this test: the time the server reads is then the one read below.
        factory.Clock.AutoAdvanceAmount = TimeSpan.Zero;
        try
        {
            var response = await LoginAsync(factory.CreateClient(), email, SeedUsers.Password);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
            Assert.NotNull(body);
            Assert.NotEmpty(body.AccessToken);
            Assert.Equal(factory.Clock.GetUtcNow().AddMinutes(15), body.ExpiresAt);
        }
        finally
        {
            factory.Clock.AutoAdvanceAmount = ApiFactory.ClockStep;
        }
    }

    [Fact]
    public async Task WrongPasswordAndUnknownEmail_AreIndistinguishable()
    {
        var client = factory.CreateClient();

        var wrongPassword = await LoginAsync(client, SeedUsers.Student1, "not-the-password");
        var unknownEmail = await LoginAsync(client, "nobody@example.edu", SeedUsers.Password);

        await ProblemAssert.AssertProblemAsync(wrongPassword, HttpStatusCode.Unauthorized, "invalid_credentials");
        await ProblemAssert.AssertProblemAsync(unknownEmail, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal(await BodyWithoutTraceIdAsync(wrongPassword), await BodyWithoutTraceIdAsync(unknownEmail));
        // The exception handler clears the response; the header must survive that.
        Assert.Equal("nosniff", Assert.Single(wrongPassword.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task MissingFields_Are400ValidationFailed()
    {
        var response = await LoginAsync(factory.CreateClient(), "", "");

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
    }

    [Fact]
    public async Task Me_WithValidToken_ReturnsTheUser()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);

        var me = await client.GetFromJsonAsync<MeResponse>("/api/auth/me");

        Assert.Equal(new MeResponse(await StudentIdAsync(), "Nguyễn Văn An", "Student"), me);
    }

    [Fact]
    public async Task Me_WithoutToken_Is401()
    {
        var response = await GetMeAsync(token: null);

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized");
    }

    [Fact]
    public async Task Me_WithForeignSignature_Is401()
    {
        var options = TestJwtOptions("another-signing-key-0123456789abcdef-012345");
        var token = new JwtTokenService(Options.Create(options), new FakeTimeProvider(DateTimeOffset.UtcNow))
            .Create(await StudentIdAsync(), UserRole.Student, 0, await SessionIdAsync()).Token;

        var response = await GetMeAsync(token);

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized");
    }

    [Fact]
    public async Task Me_WithExpiredToken_Is401()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow.AddHours(-2));
        var token = new JwtTokenService(Options.Create(TestJwtOptions()), clock)
            .Create(await StudentIdAsync(), UserRole.Student, 0, await SessionIdAsync()).Token;

        var response = await GetMeAsync(token);

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized");
    }

    [Fact]
    public async Task Me_WithUnknownRole_Is401()
    {
        var options = TestJwtOptions();
        var key = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(options.SigningKey));
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Expires = DateTime.UtcNow.AddMinutes(60),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = (await StudentIdAsync()).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = "Admin",
                ["auth_version"] = "0",
                ["sid"] = (await SessionIdAsync()).ToString("D"),
            },
        });

        var response = await GetMeAsync(token);

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized");
    }

    [Fact]
    public async Task Me_ForUserThatDoesNotExist_Is401()
    {
        var token = new JwtTokenService(Options.Create(TestJwtOptions()), factory.Clock)
            .Create(long.MaxValue, UserRole.Student, 0, await SessionIdAsync()).Token;

        var response = await GetMeAsync(token);

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized");
    }

    [Fact]
    public async Task InactiveUser_CannotUseExistingTokenOrLogin()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);
        await factory.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Email == SeedUsers.Student1);
            user.Deactivate();
            await db.SaveChangesAsync();
        });

        try
        {
            var authenticatedRequest = await client.GetAsync("/api/auth/me");
            var loginRequest = await LoginAsync(factory.CreateClient(), SeedUsers.Student1, SeedUsers.Password);

            await ProblemAssert.AssertProblemAsync(
                authenticatedRequest, HttpStatusCode.Unauthorized, "unauthorized");
            await ProblemAssert.AssertProblemAsync(loginRequest, HttpStatusCode.Unauthorized, "invalid_credentials");
        }
        finally
        {
            await factory.WithDbAsync(async db =>
            {
                var user = await db.Users.SingleAsync(u => u.Email == SeedUsers.Student1);
                user.Activate();
                await db.SaveChangesAsync();
            });
        }

        var staleToken = await client.GetAsync("/api/auth/me");
        await ProblemAssert.AssertProblemAsync(staleToken, HttpStatusCode.Unauthorized, "unauthorized");
    }

    [Fact]
    public async Task RoleChange_InvalidatesExistingToken()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);
        await factory.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Email == SeedUsers.Student1);
            user.ChangeRole(UserRole.Dean);
            await db.SaveChangesAsync();
        });

        try
        {
            var response = await client.GetAsync("/api/auth/me");
            await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized");
        }
        finally
        {
            await factory.WithDbAsync(async db =>
            {
                var user = await db.Users.SingleAsync(u => u.Email == SeedUsers.Student1);
                user.ChangeRole(UserRole.Student);
                await db.SaveChangesAsync();
            });
        }
    }

    private static async Task<string> BodyWithoutTraceIdAsync(HttpResponseMessage response)
    {
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        Assert.True(body.Remove("traceId"));
        return body.ToJsonString();
    }
}
