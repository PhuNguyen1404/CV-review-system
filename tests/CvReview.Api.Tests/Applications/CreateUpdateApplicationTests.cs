using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CvReview.Api.Features.Applications;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Applications;

public sealed class CreateUpdateApplicationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static object ValidForm() => new { fullName = "Nguyễn Văn An", gpa = 3.6 };

    private static async Task<HttpResponseMessage> PostCreateAsync(HttpClient client, object body) =>
        await client.PostAsJsonAsync("/api/applications", body);

    private static async Task<ApplicationStateDto> CreateDraftAsync(HttpClient client)
    {
        var response = await PostCreateAsync(client, new { typeCode = "SCHOLARSHIP", title = "Hồ sơ nháp", formData = ValidForm() });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ApplicationStateDto>(JsonSerializerOptions.Web))!;
    }

    [Fact]
    public async Task CreateDraft_Returns201WithDraftState_AndAuditsCreation()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);

        var response = await PostCreateAsync(
            client,
            new { typeCode = "scholarship", title = "Học bổng 2027", formData = ValidForm() });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var state = await response.Content.ReadFromJsonAsync<ApplicationStateDto>(JsonSerializerOptions.Web);
        Assert.NotNull(state);
        Assert.EndsWith($"/api/applications/{state.Id}", response.Headers.Location!.ToString());
        Assert.Equal("Draft", state.Status);
        Assert.True(state.RowVersion > 0);
        Assert.Null(state.CurrentStepOrder);

        await factory.WithDbAsync(async db =>
        {
            var log = Assert.Single(await db.AuditLogs.Where(a => a.ApplicationId == state.Id).ToListAsync());
            Assert.Equal("created", log.Action);
            Assert.Null(log.FromStatus);
            Assert.Equal(ApplicationStatus.Draft, log.ToStatus);
        });
    }

    [Fact]
    public async Task EmptyTitle_Is422InvalidInput()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);

        var response = await PostCreateAsync(client, new { typeCode = "SCHOLARSHIP", title = "", formData = ValidForm() });

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_input");
    }

    [Fact]
    public async Task MissingTitle_Is422InvalidInput()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);

        var response = await PostCreateAsync(client, new { typeCode = "SCHOLARSHIP", formData = ValidForm() });

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_input");
    }

    [Fact]
    public async Task FormDataAsArray_Is422InvalidInput()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);

        var response = await PostCreateAsync(client, new { typeCode = "SCHOLARSHIP", title = "Hồ sơ", formData = new[] { 1, 2 } });

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_input");
    }

    [Fact]
    public async Task FormDataAsString_Is422InvalidInput()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);

        var response = await PostCreateAsync(client, new { typeCode = "SCHOLARSHIP", title = "Hồ sơ", formData = "chuỗi" });

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_input");
    }

    [Fact]
    public async Task FormDataOver64Kb_Is422InvalidInput()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);

        var response = await PostCreateAsync(
            client,
            new { typeCode = "SCHOLARSHIP", title = "Hồ sơ", formData = new { text = new string('a', 70_000) } });

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_input");
    }

    [Fact]
    public async Task UnknownTypeCode_Is422UnknownApplicationType()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);

        var response = await PostCreateAsync(client, new { typeCode = "NO_SUCH_TYPE", title = "Hồ sơ", formData = ValidForm() });

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "unknown_application_type");
    }

    [Fact]
    public async Task MissingTypeCode_Is422UnknownApplicationType()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);

        var response = await PostCreateAsync(client, new { title = "Hồ sơ", formData = ValidForm() });

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "unknown_application_type");
    }

    [Fact]
    public async Task UpdateWithRowVersion_ReturnsNewRowVersion_AndStaleRowVersionIs409()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);
        var created = await CreateDraftAsync(client);

        var first = await client.PutAsJsonAsync(
            $"/api/applications/{created.Id}",
            new { title = "Sửa lần một", formData = ValidForm(), rowVersion = created.RowVersion });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var updated = await first.Content.ReadFromJsonAsync<ApplicationStateDto>(JsonSerializerOptions.Web);
        Assert.NotNull(updated);
        Assert.NotEqual(created.RowVersion, updated.RowVersion);

        var stale = await client.PutAsJsonAsync(
            $"/api/applications/{created.Id}",
            new { title = "Sửa lần hai", formData = ValidForm(), rowVersion = created.RowVersion });

        await ProblemAssert.AssertProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
    }
}
