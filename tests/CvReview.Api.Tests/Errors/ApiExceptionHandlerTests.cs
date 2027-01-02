using System.Net;
using System.Reflection;
using System.Text.Json;
using CvReview.Api.Auth;
using CvReview.Api.Errors;
using CvReview.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace CvReview.Api.Tests.Errors;

public class ApiExceptionHandlerTests
{
    private const string PipelineSigningKey = "test-signing-key-0123456789abcdef";

    private sealed class TestAuthTokenStateValidator : IAuthTokenStateValidator
    {
        public Task<bool> IsCurrentAsync(
            long userId, UserRole role, long authVersion, Guid sessionId, CancellationToken ct) =>
            Task.FromResult(true);
    }

    // The stand-in validator accepts any session, so only the shape of the claim matters.
    private const string SessionId = "0f8fad5b-d9cb-469f-a165-70867728950e";

    private static readonly Dictionary<string, int> ExpectedDomainStatuses = new()
    {
        [DomainErrors.InvalidTransition] = 409,
        [DomainErrors.ApplicationClosed] = 409,
        [DomainErrors.NotApplicant] = 403,
        [DomainErrors.NotAssignee] = 403,
        [DomainErrors.WrongRole] = 403,
        [DomainErrors.OwnApplication] = 403,
        [DomainErrors.ReasonRequired] = 422,
        [DomainErrors.NoDocuments] = 422,
        [DomainErrors.TooManyDocuments] = 422,
        [DomainErrors.InvalidInput] = 422,
        [DomainErrors.DocumentNotFound] = 404,
    };

    // Read from DomainErrors itself, so a new code without an expected status fails.
    public static TheoryData<string> DomainCodes() => new(typeof(DomainErrors)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (string)f.GetRawConstantValue()!));

    [Theory]
    [MemberData(nameof(DomainCodes))]
    public async Task DomainException_MapsToContractStatus(string code)
    {
        var response = await HandleAsync(new DomainException(code, "Rule broken."));

        Assert.Equal(ExpectedDomainStatuses[code], response.Status);
        AssertProblem(response, code, retryable: false);
        Assert.Equal("Rule broken.", response.Body.GetProperty("detail").GetString());
        Assert.Equal(LogLevel.Information, Assert.Single(response.Logs).Level);
    }

    [Fact]
    public async Task ApiException_KeepsItsStatusAndCode()
    {
        var response = await HandleAsync(new ApiException(404, ApiErrorCodes.NotFound, "Application not found."));

        Assert.Equal(404, response.Status);
        AssertProblem(response, "not_found", retryable: false);
    }

    [Fact]
    public async Task ConcurrencyException_Is409()
    {
        var response = await HandleAsync(new DbUpdateConcurrencyException("stale"));

        Assert.Equal(409, response.Status);
        AssertProblem(response, "concurrency_conflict", retryable: false);
    }

    [Fact]
    public async Task UniqueViolation_Is409Duplicate()
    {
        var inner = new PostgresException("dup", "ERROR", "ERROR", "23505");

        var response = await HandleAsync(new DbUpdateException("save failed", inner));

        Assert.Equal(409, response.Status);
        AssertProblem(response, "duplicate", retryable: false);
    }

    [Fact]
    public async Task OtherDatabaseError_Is500()
    {
        var inner = new PostgresException("fk", "ERROR", "ERROR", "23503");

        var response = await HandleAsync(new DbUpdateException("save failed", inner));

        Assert.Equal(500, response.Status);
        AssertProblem(response, "internal_error", retryable: true);
    }

    [Theory]
    [InlineData("22P05")] // unsupported Unicode escape sequence (\u0000 in jsonb)
    [InlineData("22021")] // invalid byte sequence (NUL in text)
    [InlineData("22003")] // numeric value out of range
    public async Task DataExceptionOnSave_Is422InvalidInput(string sqlState)
    {
        var inner = new PostgresException("value quoted here", "ERROR", "ERROR", sqlState);

        var response = await HandleAsync(new DbUpdateException("save failed", inner));

        Assert.Equal(422, response.Status);
        AssertProblem(response, "invalid_input", retryable: false);
        Assert.DoesNotContain("quoted", response.Body.GetRawText());
        Assert.Equal(LogLevel.Information, Assert.Single(response.Logs).Level);
    }

    [Fact]
    public async Task DataExceptionFromQuery_Is422InvalidInput()
    {
        var response = await HandleAsync(new PostgresException("bad", "ERROR", "ERROR", "22021"));

        Assert.Equal(422, response.Status);
        AssertProblem(response, "invalid_input", retryable: false);
    }

    [Fact]
    public async Task RequestBodyTooLarge_Is413FileTooLarge()
    {
        var response = await HandleAsync(new BadHttpRequestException("Request body too large.", 413));

        Assert.Equal(413, response.Status);
        AssertProblem(response, "file_too_large", retryable: false);
        Assert.Equal(LogLevel.Information, Assert.Single(response.Logs).Level);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(408)]
    public async Task OtherBadRequest_KeepsStatusAsValidationFailed(int status)
    {
        var response = await HandleAsync(new BadHttpRequestException("Unexpected end of request content.", status));

        Assert.Equal(status, response.Status);
        AssertProblem(response, "validation_failed", retryable: false);
        Assert.Equal(LogLevel.Information, Assert.Single(response.Logs).Level);
    }

    [Fact]
    public async Task UnexpectedException_Is500WithoutInternals()
    {
        Exception thrown;
        try
        {
            throw new InvalidOperationException("secret connection detail");
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }

        var response = await HandleAsync(thrown);

        Assert.Equal(500, response.Status);
        AssertProblem(response, "internal_error", retryable: true);
        Assert.Equal("An unexpected error occurred.", response.Body.GetProperty("detail").GetString());
        var raw = response.Body.GetRawText();
        Assert.DoesNotContain("InvalidOperationException", raw);
        Assert.DoesNotContain("secret", raw);
        Assert.DoesNotContain(nameof(UnexpectedException_Is500WithoutInternals), raw);
        var log = Assert.Single(response.Logs);
        Assert.Equal(LogLevel.Error, log.Level);
        Assert.Same(thrown, log.Exception);
    }

    [Fact]
    public async Task UnmappedDomainCode_Is500AndLogged()
    {
        var response = await HandleAsync(new DomainException("made_up", "x"));

        Assert.Equal(500, response.Status);
        AssertProblem(response, "internal_error", retryable: true);
        Assert.Equal(LogLevel.Error, Assert.Single(response.Logs).Level);
    }

    [Fact]
    public async Task AcceptWithoutJson_StillGetsProblemBody()
    {
        var response = await HandleAsync(
            new ApiException(404, ApiErrorCodes.NotFound, "Gone."),
            context => context.Request.Headers.Accept = "text/html");

        Assert.Equal(404, response.Status);
        AssertProblem(response, "not_found", retryable: false);
    }

    [Fact]
    public async Task AbortedRequest_WritesNoBody()
    {
        using var services = BuildServices();
        var logger = new RecordingLogger();
        var handler = new ApiExceptionHandler(services.GetRequiredService<IProblemDetailsService>(), logger);
        var context = new DefaultHttpContext { RequestServices = services, RequestAborted = new CancellationToken(true) };
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(context, new OperationCanceledException(), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(0, context.Response.Body.Length);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task Pipeline_ExceptionWith404_ReachesTheClient()
    {
        await using var app = await StartPipelineAsync();

        var response = await app.GetTestClient().GetAsync("/missing");

        await AssertHttpProblemAsync(response, HttpStatusCode.NotFound, "not_found", retryable: false);
    }

    [Fact]
    public async Task Pipeline_EndpointWithoutAuthorizeAttribute_Is401Problem()
    {
        await using var app = await StartPipelineAsync();

        var response = await app.GetTestClient().GetAsync("/locked");

        await AssertHttpProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized", retryable: false);
    }

    [Fact]
    public async Task Pipeline_TokenWithKnownRole_ReachesTheEndpoint()
    {
        await using var app = await StartPipelineAsync();

        var response = await GetLockedAsync(
            app, Token(("sub", "7"), ("role", "Student"), ("auth_version", "0"), ("sid", SessionId)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // TC-45
    [Theory]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e")]
    public async Task Pipeline_TokenWithoutReadableSessionId_Is401(string? sid)
    {
        await using var app = await StartPipelineAsync();
        (string, string)[] claims = [("sub", "7"), ("role", "Student"), ("auth_version", "0")];

        var response = await GetLockedAsync(app, Token(sid is null ? claims : [.. claims, ("sid", sid)]));

        await AssertHttpProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized", retryable: false);
    }

    [Theory]
    [InlineData("7", "Admin")]
    [InlineData("7", "1")]
    [InlineData("abc", "Student")]
    [InlineData("-7", "Student")]
    public async Task Pipeline_TokenWithUnreadableClaims_Is401(string sub, string role)
    {
        await using var app = await StartPipelineAsync();

        var response = await GetLockedAsync(
            app, Token(("sub", sub), ("role", role), ("auth_version", "0"), ("sid", SessionId)));

        await AssertHttpProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized", retryable: false);
    }

    [Fact]
    public async Task Pipeline_TokenWithoutRole_Is401()
    {
        await using var app = await StartPipelineAsync();

        var response = await GetLockedAsync(app, Token(("sub", "7"), ("auth_version", "0"), ("sid", SessionId)));

        await AssertHttpProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized", retryable: false);
    }

    [Fact]
    public async Task Pipeline_TokenWithoutAuthVersion_Is401()
    {
        await using var app = await StartPipelineAsync();

        var response = await GetLockedAsync(app, Token(("sub", "7"), ("role", "Student"), ("sid", SessionId)));

        await AssertHttpProblemAsync(response, HttpStatusCode.Unauthorized, "unauthorized", retryable: false);
    }

    [Fact]
    public async Task Pipeline_LoginLimit_Is429WithRetryAfter()
    {
        await using var app = await StartPipelineAsync();
        var client = app.GetTestClient();

        var first = await client.GetAsync("/limited");
        var second = await client.GetAsync("/limited");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        await AssertHttpProblemAsync(second, HttpStatusCode.TooManyRequests, "rate_limited", retryable: true);
        Assert.Equal(TimeSpan.FromSeconds(60), second.Headers.RetryAfter?.Delta);
    }

    [Fact]
    public async Task InvalidModelState_Is400ValidationFailed()
    {
        await using var app = await StartPipelineAsync();
        var factory = app.Services.GetRequiredService<IOptions<ApiBehaviorOptions>>().Value.InvalidModelStateResponseFactory;
        using var scope = app.Services.CreateScope();
        var action = new ActionContext(
            new DefaultHttpContext { RequestServices = scope.ServiceProvider },
            new Microsoft.AspNetCore.Routing.RouteData(),
            new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        action.ModelState.AddModelError("title", "Required.");

        var result = Assert.IsType<BadRequestObjectResult>(factory(action));

        var problem = Assert.IsType<ValidationProblemDetails>(result.Value);
        Assert.Equal(400, problem.Status);
        Assert.Equal("validation_failed", problem.Extensions["code"]?.ToString());
        Assert.Equal(false, problem.Extensions["retryable"]);
        Assert.False(string.IsNullOrEmpty(problem.Extensions["traceId"]?.ToString()));
        Assert.True(problem.Errors.ContainsKey("title"));
    }

    // Same order as Program.cs, with throwaway endpoints (the API has none yet).
    private static async Task<WebApplication> StartPipelineAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "cvreview",
            ["Jwt:Audience"] = "cvreview-api",
            ["Jwt:SigningKey"] = PipelineSigningKey,
            ["Jwt:AccessTokenMinutes"] = "60",
            ["RateLimiting:LoginPermitPerMinute"] = "1",
        });
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddJwtAuth(builder.Configuration);
        builder.Services.AddSingleton<IAuthTokenStateValidator, TestAuthTokenStateValidator>();
        builder.Services.AddApiProblems();
        builder.Services.AddControllers();

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.MapGet("/missing", IResult () => throw new ApiException(404, ApiErrorCodes.NotFound, "Gone."))
            .AllowAnonymous();
        app.MapGet("/locked", () => "secret");
        app.MapGet("/limited", () => "ok").AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Login);
        await app.StartAsync();
        return app;
    }

    // Signed with the pipeline key, so that only the claims decide the outcome.
    private static string Token(params (string Type, string Value)[] claims) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "cvreview",
            Audience = "cvreview-api",
            Expires = DateTime.UtcNow.AddMinutes(10),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(PipelineSigningKey)),
                SecurityAlgorithms.HmacSha256),
            Claims = claims.ToDictionary(c => c.Type, c => (object)c.Value),
        });

    private static Task<HttpResponseMessage> GetLockedAsync(WebApplication app, string token)
    {
        var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client.GetAsync("/locked");
    }

    private static ServiceProvider BuildServices() =>
        new ServiceCollection().AddLogging().AddApiProblems().BuildServiceProvider();

    private static async Task<Handled> HandleAsync(Exception exception, Action<HttpContext>? arrange = null)
    {
        using var services = BuildServices();
        var logger = new RecordingLogger();
        var handler = new ApiExceptionHandler(services.GetRequiredService<IProblemDetailsService>(), logger);
        var context = new DefaultHttpContext { RequestServices = services };
        var body = new MemoryStream();
        context.Response.Body = body;
        arrange?.Invoke(context);

        Assert.True(await handler.TryHandleAsync(context, exception, CancellationToken.None));

        Assert.StartsWith("application/problem+json", context.Response.ContentType);
        using var json = JsonDocument.Parse(body.ToArray());
        return new Handled(context.Response.StatusCode, json.RootElement.Clone(), logger.Entries);
    }

    private static void AssertProblem(Handled response, string code, bool retryable)
    {
        Assert.Equal(response.Status, response.Body.GetProperty("status").GetInt32());
        Assert.Equal(code, response.Body.GetProperty("code").GetString());
        Assert.Equal(retryable, response.Body.GetProperty("retryable").GetBoolean());
        Assert.False(string.IsNullOrEmpty(response.Body.GetProperty("traceId").GetString()));
        Assert.False(string.IsNullOrEmpty(response.Body.GetProperty("title").GetString()));
    }

    private static async Task AssertHttpProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string code, bool retryable)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        Assert.Equal(retryable, json.RootElement.GetProperty("retryable").GetBoolean());
        Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("traceId").GetString()));
    }

    private sealed record Handled(int Status, JsonElement Body, List<(LogLevel Level, Exception? Exception)> Logs);

    private sealed class RecordingLogger : ILogger<ApiExceptionHandler>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, exception));
    }
}
