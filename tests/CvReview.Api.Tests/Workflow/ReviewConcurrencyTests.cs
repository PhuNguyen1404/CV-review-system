using System.Net;
using System.Text.Json;
using CvReview.Api.Features.Applications;
using CvReview.Api.Features.Workflow;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Workflow;

public sealed class ReviewConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // TC-75
    [Fact]
    public async Task TwoReviewersClaimingAtOnce_OnlyOneWins()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var first = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var second = await factory.LoginAsAsync(SeedUsers.Lecturer2);
        var id = await ApplicationFlow.CreateSubmittedAsync(factory, student, SeedUsers.Student1);
        var request = new RowVersionRequest(await ApplicationFlow.GetRowVersionAsync(factory, id));

        var responses = await Task.WhenAll(
            ReviewFlowActions.PostAsync(first, id, "claim", request),
            ReviewFlowActions.PostAsync(second, id, "claim", request));

        var won = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        var lost = Assert.Single(responses, r => r != won);
        Assert.Equal(HttpStatusCode.Conflict, lost.StatusCode);
        using var problem = JsonDocument.Parse(await lost.Content.ReadAsStringAsync());
        // Which one depends on whether the loser read the row before or after the winner committed.
        Assert.Contains(
            problem.RootElement.GetProperty("code").GetString(),
            (string[])["concurrency_conflict", "invalid_transition"]);

        var winnerEmail = won == responses[0] ? SeedUsers.Lecturer1 : SeedUsers.Lecturer2;
        var winnerId = await ReviewFlowActions.UserIdAsync(factory, winnerEmail);
        await factory.WithDbAsync(async db =>
            Assert.Equal(winnerId, (await db.Applications.SingleAsync(a => a.Id == id)).AssigneeId));
        var claimed = Assert.Single(
            await ReviewFlowActions.AuditLogsAsync(factory, id), l => l.Action == AuditActions.Claimed);
        Assert.Equal(winnerId, claimed.ActorId);
    }

    // TC-78
    [Fact]
    public async Task ApproveWithAStaleRowVersion_Is409AndNothingIsRecorded()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var id = await ApplicationFlow.CreateSubmittedAsync(factory, student, SeedUsers.Student1);
        var stale = await ApplicationFlow.GetRowVersionAsync(factory, id);
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, lecturer, id));
        var logCount = (await ReviewFlowActions.AuditLogsAsync(factory, id)).Count;

        var response = await ReviewFlowActions.PostAsync(lecturer, id, "approve", new ApproveRequest(stale, null));

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Conflict, "concurrency_conflict");
        Assert.Empty(await ReviewFlowActions.ReviewsAsync(factory, id));
        Assert.Equal(logCount, (await ReviewFlowActions.AuditLogsAsync(factory, id)).Count);
    }
}
