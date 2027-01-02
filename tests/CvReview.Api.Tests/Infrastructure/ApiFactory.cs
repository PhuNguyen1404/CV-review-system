using System.Net.Http.Headers;
using System.Net.Http.Json;
using CvReview.Api.Data;
using CvReview.Api.Features.Auth;
using CvReview.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace CvReview.Api.Tests.Infrastructure;

/// <summary>The API on a real PostgreSQL, with one throwaway database per fixture.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SigningKey = "test-signing-key-0123456789abcdef-0123456789";

    private const string ServerVariable = "CVR_TEST_PG";

    private readonly string _server;
    private readonly string _database = $"cvr_test_{Guid.NewGuid():N}";

    public ApiFactory()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable);
        _server = string.IsNullOrWhiteSpace(server)
            ? throw new InvalidOperationException(
                "Set the CVR_TEST_PG environment variable to a PostgreSQL connection string without Database=, " +
                "e.g. Host=localhost;Port=5432;Username=postgres;Password=postgres")
            : server;
    }

    // Starts at the real time: JwtBearer checks token lifetime against the system clock.
    // Whole microseconds, as timestamptz stores them, and one step per read: two changes never get the same
    // UpdatedAt, so a change always writes a row and moves its rowVersion (C-40).
    public FakeTimeProvider Clock { get; } = new(TruncateToMicroseconds(DateTimeOffset.UtcNow))
    {
        AutoAdvanceAmount = ClockStep,
    };

    public static TimeSpan ClockStep { get; } = TimeSpan.FromMilliseconds(1);

    public string StorageRoot { get; } =
        Path.Combine(Path.GetTempPath(), "cvr-api-tests", Guid.NewGuid().ToString("N"));

    protected virtual IDictionary<string, string?> ExtraSettings => new Dictionary<string, string?>();

    public async Task<HttpClient> LoginAsAsync(string email)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = SeedUsers.Password });
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        return client;
    }

    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public async Task InitializeAsync()
    {
        // No try/catch for cleanup: xUnit calls DisposeAsync on a fixture whose InitializeAsync failed.
        await ExecuteOnServerAsync($"CREATE DATABASE \"{_database}\"");
        await using var scope = Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        await DevDataSeeder.SeedAsync(
            db,
            services.GetRequiredService<IPasswordHasher<User>>(),
            SeedUsers.Password,
            Clock,
            CancellationToken.None);
    }

    // Explicit: WebApplicationFactory already has a ValueTask DisposeAsync().
    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)");
        if (Directory.Exists(StorageRoot))
        {
            Directory.Delete(StorageRoot, recursive: true);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = ConnectionStringFor(_database),
            ["Jwt:SigningKey"] = SigningKey,
            ["Storage:RootPath"] = StorageRoot,
            ["RateLimiting:LoginPermitPerMinute"] = "1000",
            ["RateLimiting:RefreshPermitPerMinute"] = "1000",
            ["Seed:DefaultPassword"] = SeedUsers.Password,
            ["Outbox:Enabled"] = "false",
        };
        foreach (var (key, value) in ExtraSettings)
        {
            settings[key] = value;
        }

        builder.UseEnvironment("Testing");
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            ConfigureTestServices(services);
        });
    }

    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    // 10 ticks = 1 microsecond.
    private static DateTimeOffset TruncateToMicroseconds(DateTimeOffset value) =>
        new(value.Ticks - (value.Ticks % 10), value.Offset);

    private string ConnectionStringFor(string database) =>
        new NpgsqlConnectionStringBuilder(_server) { Database = database }.ConnectionString;

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionStringFor("postgres"));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
