using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CvReview.Api.Features;
using CvReview.Api.Features.Applications;
using CvReview.Api.Tests.Infrastructure;

namespace CvReview.Api.Tests.Applications;

// Its own class: the database is shared by the tests of one class, and this test counts rows.
public sealed class MyApplicationsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<long> CreateDraftAsync(HttpClient client, string title)
    {
        var response = await client.PostAsJsonAsync(
            "/api/applications",
            new { typeCode = "SCHOLARSHIP", title, formData = new { gpa = 3.6 } });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ApplicationStateDto>(JsonSerializerOptions.Web))!.Id;
    }

    private static async Task<PagedResult<ApplicationSummaryDto>> GetListAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/me/applications{query}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PagedResult<ApplicationSummaryDto>>(JsonSerializerOptions.Web))!;
    }

    [Fact]
    public async Task MyApplications_ListOnlyMine_WithFilterPagingAndValidation()
    {
        var student1 = await factory.LoginAsAsync(SeedUsers.Student1);
        var student2 = await factory.LoginAsAsync(SeedUsers.Student2);

        // Each draft is one minute newer than the previous one: the list is ordered by UpdatedAt.
        var mine = new List<long>();
        for (var i = 1; i <= 3; i++)
        {
            mine.Add(await CreateDraftAsync(student1, $"Hồ sơ {i}"));
            factory.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        await CreateDraftAsync(student2, "Hồ sơ của người khác");

        var all = await GetListAsync(student1, "");
        Assert.Equal(3, all.Total);
        Assert.Equal(1, all.Page);
        Assert.Equal(20, all.PageSize);
        Assert.Equal(new[] { mine[2], mine[1], mine[0] }, all.Items.Select(i => i.Id).ToArray());
        Assert.Equal("Hồ sơ 3", all.Items[0].Title);
        Assert.All(all.Items, item => Assert.Equal("Draft", item.Status));

        var drafts = await GetListAsync(student1, "?status=Draft");
        Assert.Equal(3, drafts.Total);
        var lowerCase = await GetListAsync(student1, "?status=draft");
        Assert.Equal(3, lowerCase.Total);
        var submitted = await GetListAsync(student1, "?status=Submitted");
        Assert.Equal(0, submitted.Total);
        Assert.Empty(submitted.Items);

        var page2 = await GetListAsync(student1, "?pageSize=2&page=2");
        Assert.Equal(3, page2.Total);
        Assert.Equal(2, page2.Page);
        Assert.Equal(2, page2.PageSize);
        Assert.Equal(new[] { mine[0] }, page2.Items.Select(i => i.Id).ToArray());

        foreach (var query in new[] { "?pageSize=0", "?pageSize=101", "?page=0", "?status=Foo", "?status=1" })
        {
            var response = await student1.GetAsync($"/api/me/applications{query}");
            await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        }
    }
}
