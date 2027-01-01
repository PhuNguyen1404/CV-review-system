using System.Net;
using System.Net.Http.Json;
using CvReview.Api.Features.Applications;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;

namespace CvReview.Api.Tests.Workflow;

public sealed class ReviewPermissionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // Who and which state are checked before the data: this comment alone would be a 422 invalid_input.
    private static readonly string TooLongComment = new('a', Application.MaxReasonLength + 1);

    private async Task<long> CreateSubmittedAsync()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        return await ApplicationFlow.CreateSubmittedAsync(factory, student, SeedUsers.Student1);
    }

    // TC-73
    [Fact]
    public async Task ClaimByTheWrongRole_Is403()
    {
        var id = await CreateSubmittedAsync();
        var dean = await factory.LoginAsAsync(SeedUsers.Dean1);
        var student = await factory.LoginAsAsync(SeedUsers.Student2);

        var byDean = await ReviewFlowActions.ClaimAsync(factory, dean, id);
        var byStudent = await ReviewFlowActions.ClaimAsync(factory, student, id);

        await ProblemAssert.AssertProblemAsync(byDean, HttpStatusCode.Forbidden, "wrong_role");
        await ProblemAssert.AssertProblemAsync(byStudent, HttpStatusCode.Forbidden, "forbidden");
    }

    [Theory]
    [InlineData("claim")]
    [InlineData("approve")]
    [InlineData("reject")]
    [InlineData("request-info")]
    public async Task ReviewerEndpoint_CalledByTheApplicant_Is403Forbidden(string action)
    {
        var id = await CreateSubmittedAsync();
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var rowVersion = await ApplicationFlow.GetRowVersionAsync(factory, id);

        var response = await ReviewFlowActions.PostAsync(
            student, id, action, new { rowVersion, reason = "Lý do" });

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Forbidden, "forbidden");
    }

    // TC-74
    [Fact]
    public async Task ClaimingOnesOwnApplication_Is403OwnApplication()
    {
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var id = await ApplicationFlow.CreateSubmittedAsync(factory, lecturer, SeedUsers.Lecturer1);

        var response = await ReviewFlowActions.ClaimAsync(factory, lecturer, id);

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Forbidden, "own_application");
    }

    // TC-76
    [Fact]
    public async Task ActingOnAnotherReviewersApplication_Is403NotAssignee()
    {
        var id = await CreateSubmittedAsync();
        var assignee = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var other = await factory.LoginAsAsync(SeedUsers.Lecturer2);
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, assignee, id));
        var rowVersion = await ApplicationFlow.GetRowVersionAsync(factory, id);
        var logCount = (await ReviewFlowActions.AuditLogsAsync(factory, id)).Count;

        var approve = await ReviewFlowActions.ApproveAsync(factory, other, id);
        var approveWithLongComment = await ReviewFlowActions.ApproveAsync(factory, other, id, TooLongComment);
        var reject = await ReviewFlowActions.RejectAsync(factory, other, id, "Lý do");
        var requestInfo = await ReviewFlowActions.RequestInfoAsync(factory, other, id, "Lý do");

        await ProblemAssert.AssertProblemAsync(approve, HttpStatusCode.Forbidden, "not_assignee");
        await ProblemAssert.AssertProblemAsync(approveWithLongComment, HttpStatusCode.Forbidden, "not_assignee");
        await ProblemAssert.AssertProblemAsync(reject, HttpStatusCode.Forbidden, "not_assignee");
        await ProblemAssert.AssertProblemAsync(requestInfo, HttpStatusCode.Forbidden, "not_assignee");
        Assert.Equal(rowVersion, await ApplicationFlow.GetRowVersionAsync(factory, id));
        Assert.Empty(await ReviewFlowActions.ReviewsAsync(factory, id));
        Assert.Equal(logCount, (await ReviewFlowActions.AuditLogsAsync(factory, id)).Count);
    }

    // TC-77
    [Theory]
    [InlineData("Approved")]
    [InlineData("Rejected")]
    public async Task ClosedApplication_RefusesEveryChange(string closedAs)
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var id = await CreateSubmittedAsync();
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, lecturer, id));
        ApplicationStateDto closed;
        if (closedAs == "Approved")
        {
            var dean = await factory.LoginAsAsync(SeedUsers.Dean1);
            await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ApproveAsync(factory, lecturer, id));
            await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, dean, id));
            closed = await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ApproveAsync(factory, dean, id));
        }
        else
        {
            closed = await ReviewFlowActions.ReadStateAsync(
                await ReviewFlowActions.RejectAsync(factory, lecturer, id, "Lý do"));
        }

        Assert.Equal(closedAs, closed.Status);

        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(TestFiles.Pdf), "file", "bang-diem.pdf" },
        };
        HttpResponseMessage[] responses =
        [
            await ReviewFlowActions.ClaimAsync(factory, lecturer, id),
            await ReviewFlowActions.ApproveAsync(factory, lecturer, id),
            await ReviewFlowActions.ApproveAsync(factory, lecturer, id, TooLongComment),
            await ReviewFlowActions.RejectAsync(factory, lecturer, id, "Lý do"),
            await ReviewFlowActions.RequestInfoAsync(factory, lecturer, id, "Lý do"),
            await ReviewFlowActions.ResubmitAsync(factory, student, id),
            await student.PutAsJsonAsync(
                $"/api/applications/{id}",
                new { title = "Sửa", formData = new { }, rowVersion = closed.RowVersion }),
            await student.PostAsync($"/api/applications/{id}/documents", form),
        ];

        foreach (var response in responses)
        {
            await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Conflict, "application_closed");
        }

        Assert.Equal(closed.RowVersion, await ApplicationFlow.GetRowVersionAsync(factory, id));
    }
}
