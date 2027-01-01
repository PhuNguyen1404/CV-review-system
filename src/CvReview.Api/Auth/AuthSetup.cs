using System.Text;
using System.Threading.RateLimiting;
using CvReview.Api.Errors;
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
}

public static class AuthSetup
{
    private const int LoginWindowSeconds = 60;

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
                o.Events = new JwtBearerEvents { OnTokenValidated = RejectUnreadableClaims };
            });

        // Deny by default: a public endpoint has to say [AllowAnonymous].
        services.AddAuthorization(o =>
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<JwtTokenService>();

        services.AddOptions<RateLimitingOptions>()
            .Bind(config.GetSection(RateLimitingOptions.SectionName))
            .Validate(o => o.LoginPermitPerMinute >= 1, "RateLimiting:LoginPermitPerMinute must be at least 1.")
            .ValidateOnStart();

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(RateLimitPolicies.Login, LoginPartition);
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

    // A signed token is not enough: its id and role must be ones HttpCurrentUser can read (C-17).
    // Failing here answers 401 on every [Authorize] endpoint, before any use case runs.
    private static Task RejectUnreadableClaims(TokenValidatedContext context)
    {
        if (!HttpCurrentUser.TryReadId(context.Principal, out _) || !HttpCurrentUser.TryReadRole(context.Principal, out _))
        {
            context.Fail("Invalid token claims.");
        }

        return Task.CompletedTask;
    }

    private static RateLimitPartition<string> LoginPartition(HttpContext context)
    {
        // Validated at startup (ValidateOnStart), so a bad value stops the app instead of failing each login.
        var permitLimit = context.RequestServices
            .GetRequiredService<IOptions<RateLimitingOptions>>().Value.LoginPermitPerMinute;

        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(LoginWindowSeconds),
                QueueLimit = 0,
            });
    }

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var httpContext = context.HttpContext;
        httpContext.Response.Headers.RetryAfter = LoginWindowSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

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
