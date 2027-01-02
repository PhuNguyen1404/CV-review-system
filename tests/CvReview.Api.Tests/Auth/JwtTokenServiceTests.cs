using System.Security.Claims;
using CvReview.Api.Auth;
using CvReview.Api.Errors;
using CvReview.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CvReview.Api.Tests.Auth;

public class JwtTokenServiceTests
{
    private static JwtOptions ValidOptions() => new()
    {
        Issuer = "cvreview",
        Audience = "cvreview-api",
        SigningKey = "test-signing-key-0123456789abcdef",
        AccessTokenMinutes = 60,
    };

    // Lifetime validation reads the system clock, so the fake clock has to start near it.
    private static FakeTimeProvider ClockAt(TimeSpan offsetFromNow) => new(DateTimeOffset.UtcNow + offsetFromNow);

    private static Task<TokenValidationResult> ValidateAsync(string token, JwtOptions options) =>
        new JsonWebTokenHandler { MapInboundClaims = false }
            .ValidateTokenAsync(token, AuthSetup.CreateValidationParameters(options));

    [Fact]
    public async Task Create_PutsClaimsAndExpiryInToken()
    {
        var clock = ClockAt(TimeSpan.Zero);
        var service = new JwtTokenService(Options.Create(ValidOptions()), clock);

        var sessionId = Guid.NewGuid();

        var access = service.Create(42, UserRole.Lecturer, 0, sessionId);

        Assert.Equal(clock.GetUtcNow().AddMinutes(60), access.ExpiresAt);
        var result = await ValidateAsync(access.Token, ValidOptions());
        Assert.True(result.IsValid, result.Exception?.Message);
        Assert.Equal("42", result.ClaimsIdentity.FindFirst("sub")?.Value);
        Assert.Equal("Lecturer", result.ClaimsIdentity.FindFirst("role")?.Value);
        Assert.Equal("0", result.ClaimsIdentity.FindFirst("auth_version")?.Value);
        Assert.Equal(sessionId.ToString("D"), result.ClaimsIdentity.FindFirst("sid")?.Value);
        Assert.Equal("42", result.ClaimsIdentity.Name);
        Assert.True(new ClaimsPrincipal(result.ClaimsIdentity).IsInRole("Lecturer"));
        Assert.True(Guid.TryParse(result.ClaimsIdentity.FindFirst("jti")?.Value, out _));
        var jwt = (JsonWebToken)result.SecurityToken;
        Assert.Equal(access.ExpiresAt.ToUnixTimeSeconds(), new DateTimeOffset(jwt.ValidTo).ToUnixTimeSeconds());
    }

    [Fact]
    public void Create_GivesEveryTokenItsOwnJti()
    {
        var service = new JwtTokenService(Options.Create(ValidOptions()), ClockAt(TimeSpan.Zero));

        var sessionId = Guid.NewGuid();

        var first = new JsonWebToken(service.Create(1, UserRole.Student, 0, sessionId).Token);
        var second = new JsonWebToken(service.Create(1, UserRole.Student, 0, sessionId).Token);

        Assert.NotEqual(first.Id, second.Id);
    }

    [Theory]
    [InlineData("key")]
    [InlineData("issuer")]
    [InlineData("audience")]
    public async Task ValidationParameters_RejectForeignToken(string difference)
    {
        var other = ValidOptions();
        switch (difference)
        {
            case "key": other.SigningKey = "another-signing-key-0123456789abcd"; break;
            case "issuer": other.Issuer = "someone-else"; break;
            default: other.Audience = "someone-else"; break;
        }

        var access = new JwtTokenService(Options.Create(other), ClockAt(TimeSpan.Zero))
            .Create(1, UserRole.Student, 0, Guid.NewGuid());

        Assert.False((await ValidateAsync(access.Token, ValidOptions())).IsValid);
    }

    [Fact]
    public async Task ValidationParameters_RejectExpiredToken()
    {
        var service = new JwtTokenService(Options.Create(ValidOptions()), ClockAt(TimeSpan.FromMinutes(-62)));

        var access = service.Create(1, UserRole.Student, 0, Guid.NewGuid());

        var result = await ValidateAsync(access.Token, ValidOptions());
        Assert.IsType<SecurityTokenExpiredException>(result.Exception);
    }

    [Theory]
    [InlineData("", "cvreview", "cvreview-api", 60, "Jwt:SigningKey must be at least 32 bytes.")]
    [InlineData("0123456789012345678901234567890", "cvreview", "cvreview-api", 60, "Jwt:SigningKey must be at least 32 bytes.")]
    [InlineData("01234567890123456789012345678901", "", "cvreview-api", 60, "Jwt:Issuer is required.")]
    [InlineData("01234567890123456789012345678901", "cvreview", " ", 60, "Jwt:Audience is required.")]
    [InlineData("01234567890123456789012345678901", "cvreview", "cvreview-api", 4, "Jwt:AccessTokenMinutes must be between 5 and 1440.")]
    [InlineData("01234567890123456789012345678901", "cvreview", "cvreview-api", 1441, "Jwt:AccessTokenMinutes must be between 5 and 1440.")]
    public void Validator_NamesTheBadKey(string key, string issuer, string audience, int minutes, string expected)
    {
        var options = new JwtOptions { SigningKey = key, Issuer = issuer, Audience = audience, AccessTokenMinutes = minutes };

        var result = new JwtOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Equal(expected, Assert.Single(result.Failures));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(1440)]
    public void Validator_AcceptsBoundaries(int minutes)
    {
        var options = ValidOptions();
        options.SigningKey = new string('é', 16); // 16 characters, 32 UTF-8 bytes
        options.AccessTokenMinutes = minutes;

        Assert.True(new JwtOptionsValidator().Validate(null, options).Succeeded);
    }

    [Fact]
    public void AddJwtAuth_ValidatesOptionsAtStartup()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "cvreview",
            ["Jwt:Audience"] = "cvreview-api",
            ["Jwt:AccessTokenMinutes"] = "60",
        }).Build();
        using var provider = new ServiceCollection().AddJwtAuth(config).BuildServiceProvider();

        var error = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains("Jwt:SigningKey", error.Message);
    }

    private static HttpCurrentUser CurrentUser(params (string Type, string Value)[] claims)
    {
        var identity = new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "test");
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        return new HttpCurrentUser(new HttpContextAccessor { HttpContext = context });
    }

    [Fact]
    public void CurrentUser_ReadsClaims()
    {
        var sessionId = Guid.NewGuid();
        var user = CurrentUser(("sub", "7"), ("role", "dean"), ("sid", sessionId.ToString("D")));

        Assert.Equal(7, user.Id);
        Assert.Equal(UserRole.Dean, user.Role);
        Assert.Equal(sessionId, user.SessionId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e")]
    public void CurrentUser_RejectsMissingOrMalformedSessionId(string? sid)
    {
        var user = sid is null ? CurrentUser(("sub", "7")) : CurrentUser(("sub", "7"), ("sid", sid));

        var error = Assert.Throws<ApiException>(() => user.SessionId);

        Assert.Equal(401, error.StatusCode);
        Assert.Equal(ApiErrorCodes.Unauthorized, error.Code);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("Admin")]
    [InlineData("Student,Dean")]
    [InlineData(" Dean")]
    public void CurrentUser_RejectsUnknownRole(string role)
    {
        var error = Assert.Throws<ApiException>(() => CurrentUser(("sub", "7"), ("role", role)).Role);

        Assert.Equal(401, error.StatusCode);
        Assert.Equal(ApiErrorCodes.Unauthorized, error.Code);
    }

    [Fact]
    public void CurrentUser_RejectsMissingOrMalformedClaims()
    {
        Assert.Throws<ApiException>(() => CurrentUser().Id);
        Assert.Throws<ApiException>(() => CurrentUser(("sub", "-7")).Id);
        Assert.Throws<ApiException>(() => CurrentUser(("sub", "abc")).Id);
        Assert.Throws<ApiException>(() => CurrentUser(("sub", "7")).Role);
        Assert.Throws<ApiException>(() => CurrentUser(("role", "Dean"), ("role", "Student")).Role);
    }
}
