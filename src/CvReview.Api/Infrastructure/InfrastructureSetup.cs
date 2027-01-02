using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Storage;
using CvReview.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace CvReview.Api.Infrastructure;

public static class InfrastructureSetup
{
    private const long MaxAllowedFileBytes = 50 * 1024 * 1024;

    public static IServiceCollection AddCvReviewInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        // Read through IConfiguration when first used, so that a test host can override the value.
        services.AddOptions<DatabaseOptions>()
            .Configure<IConfiguration>((o, c) => o.ConnectionString = c.GetConnectionString("Default") ?? "")
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "ConnectionStrings:Default is required.")
            .ValidateOnStart();

        services.AddDbContext<AppDbContext>((sp, o) => o
            .UseNpgsql(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetServices<IInterceptor>()));
        services.AddScoped<IAuthTokenStateValidator, DatabaseAuthTokenStateValidator>();

        services.AddOptions<StorageOptions>()
            .Bind(config.GetSection(StorageOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.RootPath), "Storage:RootPath is required.")
            .Validate(
                o => o.MaxFileBytes is >= 1 and <= MaxAllowedFileBytes,
                "Storage:MaxFileBytes must be between 1 and 52428800.")
            .ValidateOnStart();

        services.AddSingleton<IFileStorage>(sp =>
        {
            var storage = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            return new LocalFileStorage(Path.GetFullPath(Path.Combine(environment.ContentRootPath, storage.RootPath)));
        });
        services.AddHostedService<FileStorageStartupCheck>();

        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

        return services;
    }

    public static async Task InitializeDevelopmentDatabaseAsync(this WebApplication app)
    {
        var ct = app.Lifetime.ApplicationStopping;
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync(ct);
        await DevDataSeeder.SeedAsync(
            db,
            services.GetRequiredService<IPasswordHasher<User>>(),
            app.Configuration["Seed:DefaultPassword"],
            services.GetRequiredService<TimeProvider>(),
            ct);
    }

    // LocalFileStorage creates its root directory when it is built. Building it at startup means a root
    // that cannot be created stops the app, instead of failing the first upload.
    private sealed class FileStorageStartupCheck(IServiceProvider services) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            services.GetRequiredService<IFileStorage>();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
