using System.Net;
using System.Text.Json;

namespace CvReview.Api.Tests.Infrastructure;

public static class ProblemAssert
{
    public static async Task AssertProblemAsync(HttpResponseMessage r, HttpStatusCode status, string code)
    {
        Assert.Equal(status, r.StatusCode);
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
    }
}
