using System.Net;
using System.Net.Http.Json;
using CvReview.Api.Features.Applications;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Workflow;

public sealed class SubmitApplicationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Task<HttpResponseMessage> PostSubmitAsync(HttpClient client, long id, uint rowVersion) =>
        client.PostAsJsonAsync($"/api/applications/{id}/submit", new RowVersionRequest(rowVersion));

    private async Task<List<AuditLog>> SubmittedLogsAsync(long id)
    {
        List<AuditLog> logs = [];
        await factory.WithDbAsync(async db => logs = await db.AuditLogs
            .Where(a => a.ApplicationId == id && a.Action == AuditActions.Submitted)
            .ToListAsync());
        return logs;
    }

    // TC-66
    [Fact]
    public async Task Submit_NeedsADocumentThenMovesToStepOne()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student1);

        var empty = await PostSubmitAsync(student, id, await ApplicationFlow.GetRowVersionAsync(factory, id));

        await ProblemAssert.AssertProblemAsync(empty, HttpStatusCode.UnprocessableEntity, "no_documents");
        Assert.Empty(await SubmittedLogsAsync(id));

        await ApplicationFlow.UploadPdfAsync(student, id);
        var response = await PostSubmitAsync(student, id, await ApplicationFlow.GetRowVersionAsync(factory, id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var state = (await response.Content.ReadFromJsonAsync<ApplicationStateDto>())!;
        Assert.Equal("Submitted", state.Status);
        Assert.Equal(1, state.CurrentStepOrder);
        Assert.Equal(1, state.Round);
        Assert.Null(state.AssigneeId);
        Assert.Equal(await ApplicationFlow.GetRowVersionAsync(factory, id), state.RowVersion);

        var log = Assert.Single(await SubmittedLogsAsync(id));
        Assert.Equal(ApplicationStatus.Draft, log.FromStatus);
        Assert.Equal(ApplicationStatus.Submitted, log.ToStatus);

        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var read = await lecturer.GetAsync($"/api/applications/{id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    // TC-67
    [Fact]
    public async Task SubmitTwiceWithTheSameRowVersion_SecondIs409AndAuditedOnce()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student1);
        await ApplicationFlow.UploadPdfAsync(student, id);
        var rowVersion = await ApplicationFlow.GetRowVersionAsync(factory, id);

        var first = await PostSubmitAsync(student, id, rowVersion);
        var second = await PostSubmitAsync(student, id, rowVersion);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        await ProblemAssert.AssertProblemAsync(second, HttpStatusCode.Conflict, "invalid_transition");
        Assert.Single(await SubmittedLogsAsync(id));
    }
}
