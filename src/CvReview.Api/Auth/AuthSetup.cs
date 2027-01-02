using System.Text;
using System.Threading.RateLimiting;
using CvReview.Api.Errors;
using CvReview.Domain;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CvReview.Api.Auth;

public static class RateLimitPolicies
{
    public const string Login = "login";
    public const string Refresh = "refresh";
}

public static class AuthSetup
{
    private const int RateLimitWindowSeconds = 60;

    public static IServiceCollection AddJwtAuth(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((o, jwt) =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = CreateValidationParameters(jwt.Value);
                o.Events = new JwtBearerEvents { OnTokenValidated = ValidateClaimsAndAccountState };
            });

        // Deny by default: a public endpoint has to say [AllowAnonymous].
        services.AddAuthorization(o =>
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<JwtTokenService>();

        services.AddOptions<LockoutOptions>()
            .Bind(config.GetSection(LockoutOptions.SectionName))
            .Validate(
                o => o.MaxFailedAttempts is >= 1 and <= 100,
                "Auth:Lockout:MaxFailedAttempts must be between 1 and 100.")
            .Validate(
                o => o.FailureWindowMinutes is >= 1 and <= 1440,
                "Auth:Lockout:FailureWindowMinutes must be between 1 and 1440.")
            .Validate(
                o => o.LockoutMinutes is >= 1 and <= 1440,
                "Auth:Lockout:LockoutMinutes must be between 1 and 1440.")
            .ValidateOnStart();

        services.AddOptions<SessionOptions>()
            .Bind(config.GetSection(SessionOptions.SectionName))
            .Validate(
                o => o.RefreshTokenDays is >= 1 and <= 90,
                "Auth:Sessions:RefreshTokenDays must be between 1 and 90.")
            .Validate(
                o => o.MaxActiveSessionsPerUser is >= 1 and <= 100,
                "Auth:Sessions:MaxActiveSessionsPerUser must be between 1 and 100.")
            .ValidateOnStart();

        services.AddOptions<RateLimitingOptions>()
            .Bind(config.GetSection(RateLimitingOptions.SectionName))
            .Validate(o => o.LoginPermitPerMinute >= 1, "RateLimiting:LoginPermitPerMinute must be at least 1.")
            .Validate(o => o.RefreshPermitPerMinute >= 1, "RateLimiting:RefreshPermitPerMinute must be at least 1.")
            .ValidateOnStart();

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(RateLimitPolicies.Login, context => PartitionByIp(context, l => l.LoginPermitPerMinute));
            o.AddPolicy(RateLimitPolicies.Refresh, context => PartitionByIp(context, l => l.RefreshPermitPerMinute));
            o.OnRejected = OnRejectedAsync;
        });

        return services;
    }

    internal static TokenValidationParameters CreateValidationParameters(JwtOptions o) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = o.Issuer,
        ValidateAudience = true,
        ValidAudience = o.Audience,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.SigningKey)),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = "sub",
        RoleClaimType = "role",
    };

    // A signed token is not enough: its id, role and auth_version must be ones HttpCurrentUser can read (C-17),
    // and the account must still be active with the same role and auth_version in the database, so that
    // deactivating a user or changing their role or password revokes tokens already issued. The session named
    // by sid must still be usable, so that revoking it ends its access tokens at once.
    // Failing here answers 401 on every [Authorize] endpoint, before any use case runs.
    private static async Task ValidateClaimsAndAccountState(TokenValidatedContext context)
    {
        if (!HttpCurrentUser.TryReadId(context.Principal, out var userId)
            || !HttpCurrentUser.TryReadRole(context.Principal, out var role)
            || !HttpCurrentUser.TryReadAuthVersion(context.Principal, out var authVersion)
            || !HttpCurrentUser.TryReadSessionId(context.Principal, out var sessionId))
        {
            context.Fail("Invalid token claims.");
            return;
        }

        var stateValidator = context.HttpContext.RequestServices.GetRequiredService<IAuthTokenStateValidator>();
        if (!await stateValidator.IsCurrentAsync(
                userId, role, authVersion, sessionId, context.HttpContext.RequestAborted))
        {
            context.Fail("The token is no longer valid.");
        }
    }

    private static RateLimitPartition<string> PartitionByIp(
        HttpContext context, Func<RateLimitingOptions, int> permits)
    {
        // Validated at startup (ValidateOnStart), so a bad value stops the app instead of failing each request.
        var permitLimit = permits(context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value);

        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(RateLimitWindowSeconds),
                QueueLimit = 0,
            });
    }

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var httpContext = context.HttpContext;
        httpContext.Response.Headers.RetryAfter = RateLimitWindowSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too Many Requests",
            Detail = "Too many requests. Try again later.",
        };
        problem.Extensions["code"] = ApiErrorCodes.RateLimited;
        problem.Extensions["retryable"] = true;

        await ProblemSetup.WriteAsync(
            httpContext.RequestServices.GetRequiredService<IProblemDetailsService>(),
            httpContext,
            problem,
            exception: null,
            cancellationToken);
    }
}
