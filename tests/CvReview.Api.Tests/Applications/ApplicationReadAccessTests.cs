using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CvReview.Api.Features.Applications;
using CvReview.Api.Tests.Infrastructure;

namespace CvReview.Api.Tests.Applications;

public sealed class ApplicationReadAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<ApplicationStateDto> CreateDraftAsync(HttpClient student)
    {
        var response = await student.PostAsJsonAsync(
            "/api/applications",
            new { typeCode = "SCHOLARSHIP", title = "Hồ sơ của An", formData = new { gpa = 3.6 } });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ApplicationStateDto>(JsonSerializerOptions.Web))!;
    }

    [Fact]
    public async Task Applicant_CanReadOwnDraft_WithDetail()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var created = await CreateDraftAsync(student);

        var detail = await student.GetFromJsonAsync<ApplicationDetailDto>(
            $"/api/applications/{created.Id}", JsonSerializerOptions.Web);

        Assert.NotNull(detail);
        Assert.Equal(created.Id, detail.Id);
        Assert.Equal("SCHOLARSHIP", detail.TypeCode);
        Assert.Equal("Draft", detail.Status);
        Assert.Equal(3.6, detail.FormData.GetProperty("gpa").GetDouble());
        Assert.Empty(detail.Documents);
        Assert.Null(detail.CurrentStepName);
    }

    [Fact]
    public async Task OtherStudent_CannotReadOrEditAnotherApplicantsDraft_Is404()
    {
        var owner = await factory.LoginAsAsync(SeedUsers.Student1);
        var other = await factory.LoginAsAsync(SeedUsers.Student2);
        var created = await CreateDraftAsync(owner);

        var read = await other.GetAsync($"/api/applications/{created.Id}");
        var write = await other.PutAsJsonAsync(
            $"/api/applications/{created.Id}",
            new { title = "Chiếm quyền", formData = new { gpa = 4 }, rowVersion = created.RowVersion });

        await ProblemAssert.AssertProblemAsync(read, HttpStatusCode.NotFound, "not_found");
        await ProblemAssert.AssertProblemAsync(write, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Lecturer_CannotReadAnotherApplicantsDraft_Is404()
    {
        var owner = await factory.LoginAsAsync(SeedUsers.Student1);
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var created = await CreateDraftAsync(owner);

        var response = await lecturer.GetAsync($"/api/applications/{created.Id}");

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.NotFound, "not_found");
    }
}
