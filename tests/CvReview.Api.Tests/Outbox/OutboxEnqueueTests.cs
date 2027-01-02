using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CvReview.Api.Data;
using CvReview.Api.Features.Applications;
using CvReview.Api.Outbox;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Api.Tests.Workflow;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Outbox;

public sealed class OutboxEnqueueTests : IAsyncLifetime
{
    private readonly OutboxFactory factory = new();

    public Task InitializeAsync() => factory.InitializeAsync();

    public Task DisposeAsync() => ((IAsyncLifetime)factory).DisposeAsync();

    [Fact]
    public async Task FinalApproval_EnqueuesOneStatusNotification()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var dean = await factory.LoginAsAsync(SeedUsers.Dean1);
        var id = await ApplicationFlow.CreateSubmittedAsync(factory, student, SeedUsers.Student1);

        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, lecturer, id));
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ApproveAsync(factory, lecturer, id));
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, dean, id));
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ApproveAsync(factory, dean, id));

        List<OutboxMessage> messages = [];
        await factory.WithDbAsync(async db => messages = await db.OutboxMessages
            .AsNoTracking()
            .ToListAsync());

        var message = Assert.Single(messages);
        Assert.Equal(OutboxMessageTypes.StatusChanged, message.Type);
        var payload = JsonSerializer.Deserialize<StatusChangedPayload>(message.Payload, JsonSerializerOptions.Web);
        Assert.NotNull(payload);
        Assert.Equal(id, payload.ApplicationId);
        Assert.Equal(await ReviewFlowActions.UserIdAsync(factory, SeedUsers.Student1), payload.ApplicantId);
        Assert.Equal(nameof(ApplicationStatus.Approved), payload.ToStatus);
        Assert.Null(payload.Reason);
    }

    [Fact]
    public async Task FailedSave_DoesNotPersistFinalTransitionOrOutboxMessage()
    {
        var student = await factory.LoginAsAsync(SeedUsers.Student1);
        var lecturer = await factory.LoginAsAsync(SeedUsers.Lecturer1);
        var dean = await factory.LoginAsAsync(SeedUsers.Dean1);
        var id = await ApplicationFlow.CreateSubmittedAsync(factory, student, SeedUsers.Student1);
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, lecturer, id));
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ApproveAsync(factory, lecturer, id));
        await ReviewFlowActions.ReadStateAsync(await ReviewFlowActions.ClaimAsync(factory, dean, id));

        factory.SaveInterceptor.FailNext = true;
        var response = await ReviewFlowActions.ApproveAsync(factory, dean, id);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await factory.WithDbAsync(async db =>
        {
            var application = await db.Applications.AsNoTracking().SingleAsync(a => a.Id == id);
            Assert.Equal(ApplicationStatus.InReview, application.Status);
            Assert.Empty(await db.OutboxMessages.AsNoTracking().ToListAsync());
            var existingReview = Assert.Single(
                await db.Reviews.AsNoTracking().Where(r => r.ApplicationId == id).ToListAsync());
            Assert.Equal(1, existingReview.StepId);
            Assert.Equal(ReviewDecision.Approved, existingReview.Decision);
        });
    }
}
