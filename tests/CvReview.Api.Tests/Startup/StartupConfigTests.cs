using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CvReview.Api.Tests.Startup;

public sealed class StartupConfigTests : IDisposable
{
    // Never opened: the app only connects on the first query.
    private const string UnusedConnectionString = "Host=localhost;Port=5432;Database=cvr_unused;Username=postgres";

    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "cvr-api-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public void EmptyConnectionString_StopsStartupAndNamesTheKey()
    {
        var storageRoot = Path.Combine(_tempRoot, "uploads");
        using var factory = Factory(b => b
            .UseSetting("ConnectionStrings:Default", "")
            .UseSetting("Storage:RootPath", storageRoot));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("ConnectionStrings:Default", error.ToString());
    }

    [Fact]
    public void ValidSettings_Start()
    {
        using var factory = Factory(b => b
            .UseSetting("ConnectionStrings:Default", UnusedConnectionString)
            .UseSetting("Storage:RootPath", Path.Combine(_tempRoot, "uploads")));

        using var client = factory.CreateClient();

        Assert.True(Directory.Exists(Path.Combine(_tempRoot, "uploads")));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void LoginPermitBelowOne_StopsStartupAndNamesTheKey(string permit)
    {
        using var factory = Factory(b => b
            .UseSetting("ConnectionStrings:Default", UnusedConnectionString)
            .UseSetting("Storage:RootPath", Path.Combine(_tempRoot, "uploads"))
            .UseSetting("RateLimiting:LoginPermitPerMinute", permit));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("RateLimiting:LoginPermitPerMinute", error.ToString());
    }

    [Theory]
    [InlineData("Auth:Lockout:MaxFailedAttempts", "0")]
    [InlineData("Auth:Lockout:MaxFailedAttempts", "101")]
    [InlineData("Auth:Lockout:FailureWindowMinutes", "0")]
    [InlineData("Auth:Lockout:FailureWindowMinutes", "1441")]
    [InlineData("Auth:Lockout:LockoutMinutes", "0")]
    [InlineData("Auth:Lockout:LockoutMinutes", "1441")]
    [InlineData("Auth:Sessions:RefreshTokenDays", "0")] // TC-44
    [InlineData("Auth:Sessions:RefreshTokenDays", "91")]
    [InlineData("Auth:Sessions:MaxActiveSessionsPerUser", "0")]
    [InlineData("Auth:Sessions:MaxActiveSessionsPerUser", "101")]
    public void AuthSettingOutOfRange_StopsStartupAndNamesTheKey(string key, string value)
    {
        using var factory = Factory(b => b
            .UseSetting("ConnectionStrings:Default", UnusedConnectionString)
            .UseSetting("Storage:RootPath", Path.Combine(_tempRoot, "uploads"))
            .UseSetting(key, value));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains($"{key} must be between", error.ToString());
    }

    // TC-44
    [Fact]
    public void RefreshPermitBelowOne_StopsStartupAndNamesTheKey()
    {
        using var factory = Factory(b => b
            .UseSetting("ConnectionStrings:Default", UnusedConnectionString)
            .UseSetting("Storage:RootPath", Path.Combine(_tempRoot, "uploads"))
            .UseSetting("RateLimiting:RefreshPermitPerMinute", "0"));

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("RateLimiting:RefreshPermitPerMinute", error.ToString());
    }

    [Fact]
    public void StorageRootThatCannotBeCreated_StopsStartup()
    {
        // A directory cannot be created below a file.
        Directory.CreateDirectory(_tempRoot);
        var file = Path.Combine(_tempRoot, "not-a-directory");
        File.WriteAllText(file, "");

        using var factory = Factory(b => b
            .UseSetting("ConnectionStrings:Default", UnusedConnectionString)
            .UseSetting("Storage:RootPath", Path.Combine(file, "uploads")));

        Assert.ThrowsAny<IOException>(() => factory.CreateClient());
    }

    private static WebApplicationFactory<Program> Factory(Action<IWebHostBuilder> configure) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing")
                .UseSetting("Jwt:SigningKey", "test-signing-key-0123456789abcdef-0123456789");
            configure(b);
        });
}
