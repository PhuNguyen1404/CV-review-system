using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CvReview.Api.Auth;
using CvReview.Api.Features.Auth;
using CvReview.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CvReview.Api.Tests.Auth;

public sealed class TokenLoggingFactory : ApiFactory
{
    private readonly CapturingProvider _provider = new();

    public ConcurrentQueue<string> Messages => _provider.Messages;

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<ILoggerProvider>(_provider);

    // Every formatted message, exception included, as it would reach a log sink.
    private sealed class CapturingProvider : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Messages.Enqueue(exception is null
                ? formatter(state, null)
                : $"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }
}

public sealed class TokenLoggingTests(TokenLoggingFactory factory) : IClassFixture<TokenLoggingFactory>
{
    // TC-43
    [Fact]
    public async Task LoginRefreshLogout_WritesNoTokenOrHashToTheLog()
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/auth/login", new { email = SeedUsers.Student1, password = SeedUsers.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var first = (await login.Content.ReadFromJsonAsync<LoginResponse>())!;

        var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var second = (await refresh.Content.ReadFromJsonAsync<LoginResponse>())!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
        var logout = await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = second.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var secrets = new[]
        {
            first.RefreshToken,
            second.RefreshToken,
            RefreshTokenCodec.Hash(first.RefreshToken),
            RefreshTokenCodec.Hash(second.RefreshToken),
            first.AccessToken,
            second.AccessToken,
        };
        var messages = factory.Messages.ToArray();
        Assert.NotEmpty(messages);
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(messages, message => message.Contains(secret, StringComparison.Ordinal));
        }
    }
}
