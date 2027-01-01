using System.Net;
using System.Net.Http.Json;
using CvReview.Api.Tests.Infrastructure;

namespace CvReview.Api.Tests.Auth;

public sealed class LoginRateLimitFactory : ApiFactory
{
    protected override IDictionary<string, string?> ExtraSettings =>
        new Dictionary<string, string?> { ["RateLimiting:LoginPermitPerMinute"] = "3" };
}

public sealed class LoginRateLimitTests(LoginRateLimitFactory factory) : IClassFixture<LoginRateLimitFactory>
{
    [Fact]
    public async Task FourthLoginInAMinute_Is429WithRetryAfter()
    {
        var client = factory.CreateClient();
        var credentials = new { email = SeedUsers.Student1, password = SeedUsers.Password };

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var allowed = await client.PostAsJsonAsync("/api/auth/login", credentials);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        var rejected = await client.PostAsJsonAsync("/api/auth/login", credentials);

        await ProblemAssert.AssertProblemAsync(rejected, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.NotNull(rejected.Headers.RetryAfter);
    }
}
