using System.Net;
using System.Net.Http.Json;
using CvReview.Api.Features.Workflow;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Workflow;

public sealed class ApplicationHistoryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // TC-81
    [Fact]
    public async Task History_ReadableByApplicantAndReviewerInOrder_HiddenFromOthersAndReadOnly()
    {
        var student1 = await factory.LoginAsAsync(SeedUsers.Student1);
        var student2 = await factory.LoginAsAsync(SeedUsers.Student2);
        var lecturer1 = await factory.LoginAsAsync(SeedUsers.Lecturer1);

        var id = await ApplicationFlow.CreateSubmittedAsync(factory, student1, SeedUsers.Student1);
        await DomainFlow.ClaimAsync(factory, id, SeedUsers.Lecturer1);
        await DomainFlow.RequestInfoAsync(factory, id, SeedUsers.Lecturer1, "Cần bổ sung bảng điểm.");
        await DomainFlow.ResubmitAsync(factory, id, SeedUsers.Student1);

        var expected = new[]
        {
            AuditActions.Created,
            AuditActions.Submitted,
            AuditActions.Claimed,
            AuditActions.InfoRequested,
            AuditActions.Resubmitted,
        };
        foreach (var client in new[] { student1, lecturer1 })
        {
            var response = await client.GetAsync($"/api/applications/{id}/history");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var entries = (await response.Content.ReadFromJsonAsync<List<AuditEntryDto>>())!;
            Assert.Equal(expected, entries.Select(e => e.Action));

            var claimed = entries[2];
            Assert.Equal("Submitted", claimed.FromStatus);
            Assert.Equal("InReview", claimed.ToStatus);
        }

        var hidden = await student2.GetAsync($"/api/applications/{id}/history");
        await ProblemAssert.AssertProblemAsync(hidden, HttpStatusCode.NotFound, "not_found");

        foreach (var method in new[] { HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
        {
            using var request = new HttpRequestMessage(method, $"/api/applications/{id}/history");
            var response = await student1.SendAsync(request);
            await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.MethodNotAllowed, "method_not_allowed");
        }
    }

    // C-18
    [Fact]
    public async Task History_IsCappedAt500Entries_OldestFirstByTimeThenId()
    {
        const int added = 600;
        var student1 = await factory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student1);

        // Newest first and two rows per instant: neither the insert order nor the Id alone is the right order.
        List<(long Id, DateTimeOffset CreatedAt)> stored = [];
        await factory.WithDbAsync(async db =>
        {
            var app = await db.Applications.SingleAsync(a => a.Id == id);
            var start = factory.Clock.GetUtcNow();
            for (var i = 0; i < added; i++)
            {
                var at = start + TimeSpan.FromMilliseconds((added - i) / 2);
                db.AuditLogs.Add(AuditLog.Record(app, app.ApplicantId, AuditActions.Created, null, at, $"entry {i}"));
            }

            await db.SaveChangesAsync();
            stored = (await db.AuditLogs.AsNoTracking().Where(l => l.ApplicationId == id).ToListAsync())
                .Select(l => (l.Id, l.CreatedAt))
                .ToList();
        });
        var expected = stored
            .OrderBy(l => l.CreatedAt)
            .ThenBy(l => l.Id)
            .Take(500)
            .Select(l => l.Id);

        var response = await student1.GetAsync($"/api/applications/{id}/history");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(added + 1, stored.Count);
        var entries = (await response.Content.ReadFromJsonAsync<List<AuditEntryDto>>())!;
        Assert.Equal(500, entries.Count);
        Assert.Equal(expected, entries.Select(e => e.Id));
    }
}
