using System.Net;
using System.Net.Http.Json;
using CvReview.Api.Features;
using CvReview.Api.Features.Applications;
using CvReview.Api.Tests.Infrastructure;

namespace CvReview.Api.Tests.Workflow;

public sealed class ReviewQueueTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // TC-80
    [Fact]
    public async Task Queue_shows_only_own_role_step_and_not_own_applications()
    {
        var student1 = await factory.LoginAsAsync(SeedUsers.Student1);
        var student2 = await factory.LoginAsAsync(SeedUsers.Student2);
        var lecturer1 = await factory.LoginAsAsync(SeedUsers.Lecturer1);

        // A: student1's, waiting at step 1. B: student2's, already past step 1. C: lecturer1's own, at step 1.
        // D: student2's, still Submitted at step 1. E: student2's, at step 1 but claimed by lecturer2.
        var a = await ApplicationFlow.CreateSubmittedAsync(factory, student1, SeedUsers.Student1);
        var b = await ApplicationFlow.CreateSubmittedAsync(factory, student2, SeedUsers.Student2);
        await DomainFlow.ClaimAsync(factory, b, SeedUsers.Lecturer2);
        await DomainFlow.ApproveAsync(factory, b, SeedUsers.Lecturer2, nextStepId: 2);
        var c = await ApplicationFlow.CreateSubmittedAsync(factory, lecturer1, SeedUsers.Lecturer1);
        var d = await ApplicationFlow.CreateSubmittedAsync(factory, student2, SeedUsers.Student2);
        var e = await ApplicationFlow.CreateSubmittedAsync(factory, student2, SeedUsers.Student2);
        await DomainFlow.ClaimAsync(factory, e, SeedUsers.Lecturer2);

        var before = await QueueAsync(lecturer1, "?pageSize=100");
        var beforeIds = before.Items.Select(i => i.Id).ToList();
        Assert.Contains(a, beforeIds);
        Assert.Contains(d, beforeIds);
        Assert.Contains(e, beforeIds);
        Assert.DoesNotContain(b, beforeIds);
        Assert.DoesNotContain(c, beforeIds);

        await DomainFlow.ClaimAsync(factory, a, SeedUsers.Lecturer1);

        // D (not claimed) and E (claimed by lecturer2) are both in the queue: only the filter can drop them.
        var assigned = await QueueAsync(lecturer1, "?assignedToMe=true&pageSize=100");
        Assert.Equal(new[] { a }, assigned.Items.Select(i => i.Id));

        var inReview = await QueueIdsAsync(lecturer1, "?status=InReview&pageSize=100");
        Assert.Contains(a, inReview);
        Assert.Contains(e, inReview);
        Assert.DoesNotContain(d, inReview);

        var submitted = await QueueIdsAsync(lecturer1, "?status=Submitted&pageSize=100");
        Assert.Contains(d, submitted);
        Assert.DoesNotContain(a, submitted);
        Assert.DoesNotContain(e, submitted);

        var badStatus = await lecturer1.GetAsync("/api/me/review-queue?status=Approved");
        await ProblemAssert.AssertProblemAsync(badStatus, HttpStatusCode.BadRequest, "validation_failed");

        var forbidden = await student1.GetAsync("/api/me/review-queue");
        await ProblemAssert.AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, "forbidden");
    }

    // TC-82
    [Fact]
    public async Task ApplicationReturnedByDean_ReturnsToDeanQueueAfterResubmit()
    {
        var student1 = await factory.LoginAsAsync(SeedUsers.Student1);
        var dean1 = await factory.LoginAsAsync(SeedUsers.Dean1);
        var lecturer1 = await factory.LoginAsAsync(SeedUsers.Lecturer1);

        var id = await ApplicationFlow.CreateSubmittedAsync(factory, student1, SeedUsers.Student1);
        await DomainFlow.ClaimAsync(factory, id, SeedUsers.Lecturer2);
        await DomainFlow.ApproveAsync(factory, id, SeedUsers.Lecturer2, nextStepId: 2);
        await DomainFlow.ClaimAsync(factory, id, SeedUsers.Dean1);
        await DomainFlow.RequestInfoAsync(factory, id, SeedUsers.Dean1, "Cần bổ sung bảng điểm.");
        await DomainFlow.ResubmitAsync(factory, id, SeedUsers.Student1);

        var dean = await QueueAsync(dean1, "?pageSize=100");
        var item = Assert.Single(dean.Items, i => i.Id == id);
        Assert.Equal("Submitted", item.Status);
        Assert.Equal(2, item.CurrentStepOrder);
        Assert.Equal(2, item.Round);
        Assert.Null(item.AssigneeId);

        var lecturer = await QueueAsync(lecturer1, "?pageSize=100");
        Assert.DoesNotContain(lecturer.Items, i => i.Id == id);
    }

    private static async Task<PagedResult<ApplicationSummaryDto>> QueueAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/me/review-queue{query}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PagedResult<ApplicationSummaryDto>>())!;
    }

    private static async Task<List<long>> QueueIdsAsync(HttpClient client, string query) =>
        (await QueueAsync(client, query)).Items.Select(i => i.Id).ToList();
}
