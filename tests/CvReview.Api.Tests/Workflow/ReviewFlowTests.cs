using System.Net;
using System.Net.Http.Json;
using CvReview.Api.Features.Applications;
using CvReview.Api.Features.Workflow;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Workflow;

public sealed class ReviewFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // TC-70
    [Fact]
    public async Task BothStepsApprove_ApplicationIsApprovedWithReviewsAndAuditTrail()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var dean = await factory.LoginAsAsync(SeedUsers.Dean1);
        var create = await student.PostAsJsonAsync(
            "/api/applications",
            new { typeCode = "SCHOLARSHIP", title = "Học bổng 2027", formData = new { gpa = 3.6 } });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<ApplicationStateDto>())!.Id;
        await ApplicationFlow.UploadPdfAsync(student, id);
        await ApplicationFlow.SubmitAsync(factory, student, id);

        var claimed = await ReviewFlowActions.ReadStateAsync(
            await ReviewFlowActions.ClaimAsync(factory, lecturer, id));
        Assert.Equal("InReview", claimed.Status);
        Assert.Equal(await ReviewFlowActions.UserIdAsync(factory, SeedUsers.Lecturer1), claimed.AssigneeId);

        var firstApproval = await ReviewFlowActions.ReadStateAsync(
            await ReviewFlowActions.ApproveAsync(factory, lecturer, id, "  Đủ điều kiện  "));
        Assert.Equal("Submitted", firstApproval.Status);
        Assert.Equal(2, firstApproval.CurrentStepOrder);
        Assert.Null(firstApproval.AssigneeId);

        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, dean, id));
        var final = await ReviewFlowActions.ReadStateAsync(
            await ReviewFlowActions.ApproveAsync(factory, dean, id));
        Assert.Equal("Approved", final.Status);
        Assert.Null(final.AssigneeId);
        Assert.Equal(await ApplicationFlow.GetRowVersionAsync(factory, id), final.RowVersion);

        var lecturerId = await ReviewFlowActions.UserIdAsync(factory, SeedUsers.Lecturer1);
        var deanId = await ReviewFlowActions.UserIdAsync(factory, SeedUsers.Dean1);
        var reviews = await ReviewFlowActions.ReviewsAsync(factory, id);
        Assert.Equal(
            [
                (1, 1, lecturerId, ReviewDecision.Approved, "Đủ điều kiện"),
                (2, 1, deanId, ReviewDecision.Approved, null),
            ],
            reviews.Select(r => (r.StepId, r.Round, r.ReviewerId, r.Decision, r.Comment)));

        var logs = await ReviewFlowActions.AuditLogsAsync(factory, id);
        Assert.Equal(
            [
                (AuditActions.Created, null, ApplicationStatus.Draft),
                (AuditActions.Submitted, ApplicationStatus.Draft, ApplicationStatus.Submitted),
                (AuditActions.Claimed, ApplicationStatus.Submitted, ApplicationStatus.InReview),
                (AuditActions.Approved, ApplicationStatus.InReview, ApplicationStatus.Submitted),
                (AuditActions.Claimed, ApplicationStatus.Submitted, ApplicationStatus.InReview),
                (AuditActions.Approved, (ApplicationStatus?)ApplicationStatus.InReview, ApplicationStatus.Approved),
            ],
            logs.Select(l => (l.Action, l.FromStatus, l.ToStatus)));
        Assert.Equal("Đủ điều kiện", logs[3].Detail);
        Assert.Null(logs[5].Detail);
    }

    [Fact]
    public async Task ApproveWithACommentOver2000Characters_Is422AndNothingIsRecorded()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var id = await ApplicationFlow.CreateSubmittedAsync(factory, student, SeedUsers.Student1);
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, lecturer, id));
        var logCount = (await ReviewFlowActions.AuditLogsAsync(factory, id)).Count;

        var response = await ReviewFlowActions.ApproveAsync(
            factory, lecturer, id, new string('a', Application.MaxReasonLength + 1));

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_input");
        Assert.Empty(await ReviewFlowActions.ReviewsAsync(factory, id));
        Assert.Equal(logCount, (await ReviewFlowActions.AuditLogsAsync(factory, id)).Count);
    }

    // TC-71
    [Fact]
    public async Task Reject_NeedsAReasonThenClosesTheApplication()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var id = await ApplicationFlow.CreateSubmittedAsync(factory, student, SeedUsers.Student1);
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, lecturer, id));

        var empty = await ReviewFlowActions.RejectAsync(factory, lecturer, id, "");

        await ProblemAssert.AssertProblemAsync(empty, HttpStatusCode.UnprocessableEntity, "reason_required");
        Assert.Empty(await ReviewFlowActions.ReviewsAsync(factory, id));

        var state = await ReviewFlowActions.ReadStateAsync(
            await ReviewFlowActions.RejectAsync(factory, lecturer, id, "  Thiếu bảng điểm  "));

        Assert.Equal("Rejected", state.Status);
        Assert.Null(state.AssigneeId);
        var review = Assert.Single(await ReviewFlowActions.ReviewsAsync(factory, id));
        Assert.Equal(ReviewDecision.Rejected, review.Decision);
        Assert.Equal("Thiếu bảng điểm", review.Comment);
        Assert.Equal(1, review.StepId);
        var logs = await ReviewFlowActions.AuditLogsAsync(factory, id);
        var log = logs[^1];
        Assert.Equal(AuditActions.Rejected, log.Action);
        Assert.Equal(ApplicationStatus.InReview, log.FromStatus);
        Assert.Equal(ApplicationStatus.Rejected, log.ToStatus);
        Assert.Equal("Thiếu bảng điểm", log.Detail);

        // One transition, one instant: its audit row carries the time the application and the review got.
        var application = await ApplicationAsync(id);
        Assert.Equal(application.UpdatedAt, log.CreatedAt);
        Assert.Equal(review.CreatedAt, log.CreatedAt);
        var submitted = Assert.Single(logs, l => l.Action == AuditActions.Submitted);
        Assert.Equal(application.SubmittedAt, submitted.CreatedAt);
    }

    // TC-72
    [Fact]
    public async Task RequestInfoAtStepTwo_ResubmitReturnsToStepTwoInRoundTwo()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var dean = await factory.LoginAsAsync(SeedUsers.Dean1);
        var id = await ApplicationFlow.CreateSubmittedAsync(factory, student, SeedUsers.Student1);
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, lecturer, id));
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ApproveAsync(factory, lecturer, id));
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, dean, id));

        var needsInfo = await ReviewFlowActions.ReadStateAsync(
            await ReviewFlowActions.RequestInfoAsync(factory, dean, id, "Bổ sung giấy khen"));

        Assert.Equal("NeedsInfo", needsInfo.Status);
        Assert.Equal(2, needsInfo.CurrentStepOrder);
        Assert.Null(needsInfo.AssigneeId);

        var update = await student.PutAsJsonAsync(
            $"/api/applications/{id}",
            new { title = "Hồ sơ đã bổ sung", formData = new { gpa = 3.7 }, rowVersion = needsInfo.RowVersion });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        await ApplicationFlow.UploadPdfAsync(student, id);

        var resubmitted = await ReviewFlowActions.ReadStateAsync(
            await ReviewFlowActions.ResubmitAsync(factory, student, id));

        Assert.Equal("Submitted", resubmitted.Status);
        Assert.Equal(2, resubmitted.CurrentStepOrder);
        Assert.Equal(2, resubmitted.Round);

        var reclaimed = await ReviewFlowActions.ReadStateAsync(
            await ReviewFlowActions.ClaimAsync(factory, dean, id));
        Assert.Equal("InReview", reclaimed.Status);

        var asked = (await ReviewFlowActions.ReviewsAsync(factory, id))[^1];
        Assert.Equal(ReviewDecision.NeedsInfo, asked.Decision);
        Assert.Equal((2, 1), (asked.StepId, asked.Round));
        Assert.Equal("Bổ sung giấy khen", asked.Comment);
        var logs = await ReviewFlowActions.AuditLogsAsync(factory, id);
        var requested = Assert.Single(logs, l => l.Action == AuditActions.InfoRequested);
        Assert.Equal(ApplicationStatus.NeedsInfo, requested.ToStatus);
        Assert.Equal("Bổ sung giấy khen", requested.Detail);
        var back = Assert.Single(logs, l => l.Action == AuditActions.Resubmitted);
        Assert.Equal(ApplicationStatus.NeedsInfo, back.FromStatus);
        Assert.Equal(ApplicationStatus.Submitted, back.ToStatus);
    }

    private async Task<Application> ApplicationAsync(long id)
    {
        Application? application = null;
        await factory.WithDbAsync(async db =>
            application = await db.Applications.AsNoTracking().SingleAsync(a => a.Id == id));
        return application!;
    }
}

// Shared by the review test classes.
internal static class ReviewFlowActions
{
    public static Task<HttpResponseMessage> PostAsync<T>(HttpClient c, long id, string action, T body) =>
        c.PostAsJsonAsync($"/api/applications/{id}/{action}", body);

    public static async Task<HttpResponseMessage> ClaimAsync(ApiFactory f, HttpClient c, long id) =>
        await PostAsync(c, id, "claim", new RowVersionRequest(await ApplicationFlow.GetRowVersionAsync(f, id)));

    public static async Task<HttpResponseMessage> ApproveAsync(
        ApiFactory f, HttpClient c, long id, string? comment = null) =>
        await PostAsync(c, id, "approve", new ApproveRequest(await ApplicationFlow.GetRowVersionAsync(f, id), comment));

    public static async Task<HttpResponseMessage> RejectAsync(ApiFactory f, HttpClient c, long id, string? reason) =>
        await PostAsync(c, id, "reject", new ReasonRequest(await ApplicationFlow.GetRowVersionAsync(f, id), reason));

    public static async Task<HttpResponseMessage> RequestInfoAsync(
        ApiFactory f, HttpClient c, long id, string? reason) =>
        await PostAsync(
            c, id, "request-info", new ReasonRequest(await ApplicationFlow.GetRowVersionAsync(f, id), reason));

    public static async Task<HttpResponseMessage> ResubmitAsync(ApiFactory f, HttpClient c, long id) =>
        await PostAsync(c, id, "resubmit", new RowVersionRequest(await ApplicationFlow.GetRowVersionAsync(f, id)));

    public static async Task<ApplicationStateDto> ReadStateAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ApplicationStateDto>())!;
    }

    public static async Task<long> UserIdAsync(ApiFactory f, string email)
    {
        long id = 0;
        await f.WithDbAsync(async db => id = (await db.Users.SingleAsync(u => u.Email == email)).Id);
        return id;
    }

    public static async Task<List<AuditLog>> AuditLogsAsync(ApiFactory f, long applicationId)
    {
        List<AuditLog> logs = [];
        await f.WithDbAsync(async db => logs = await db.AuditLogs
            .Where(a => a.ApplicationId == applicationId)
            .OrderBy(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .ToListAsync());
        return logs;
    }

    public static async Task<List<Review>> ReviewsAsync(ApiFactory f, long applicationId)
    {
        List<Review> reviews = [];
        await f.WithDbAsync(async db => reviews = await db.Reviews
            .Where(r => r.ApplicationId == applicationId)
            .OrderBy(r => r.Id)
            .ToListAsync());
        return reviews;
    }
}
