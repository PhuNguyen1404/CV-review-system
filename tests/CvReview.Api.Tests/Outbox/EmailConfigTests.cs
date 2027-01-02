using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CvReview.Api.Tests.Outbox;

public sealed class EmailConfigTests : IDisposable
{
    private readonly string tempRoot = Path.Combine(Path.GetTempPath(), "cvr-api-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(tempRoot))
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData("Email:SmtpHost", "", "Email:SmtpHost is required.")]
    [InlineData("Email:SmtpPort", "0", "Email:SmtpPort must be between 1 and 65535.")]
    public void InvalidEmailSettings_StopStartupAndNameTheKey(string key, string value, string expectedMessage)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing")
                .UseSetting("ConnectionStrings:Default", "Host=localhost;Database=unused")
                .UseSetting("Jwt:SigningKey", "test-signing-key-0123456789abcdef-0123456789")
                .UseSetting("Storage:RootPath", tempRoot)
                .UseSetting("Outbox:Enabled", "false")
                .UseSetting(key, value);
        });

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(expectedMessage, exception.ToString());
    }
}
