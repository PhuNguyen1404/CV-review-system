using System.Text.Json;
using CvReview.Api.Data;
using CvReview.Api.Outbox;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CvReview.Api.Tests.Outbox;

public sealed class OutboxDispatcherTests : IAsyncLifetime
{
    private readonly OutboxFactory factory = new();

    public Task InitializeAsync() => factory.InitializeAsync();

    public Task DisposeAsync() => ((IAsyncLifetime)factory).DisposeAsync();

    [Fact]
    public async Task ProcessBatch_SendsStatusEmailAndMarksMessageProcessed()
    {
        var (applicationId, messageId) = await CreateStatusMessageAsync();

        Assert.Equal(1, await ProcessBatchAsync());

        var email = Assert.Single(factory.EmailSender.Sent);
        Assert.Equal("student1@example.edu", email.To);
        Assert.Equal($"Hồ sơ #{applicationId} đã được duyệt", email.Subject);
        Assert.Contains("Hồ sơ \"Hồ sơ test\" của bạn đã được duyệt.", email.TextBody);
        Assert.Equal($"{messageId}@cvreview.local", email.MessageId);
        var message = await ReadMessageAsync(messageId);
        Assert.NotNull(message.ProcessedAt);
        Assert.Null(message.NextAttemptAt);
        Assert.Equal(0, message.Attempts);
    }

    [Fact]
    public async Task FailedSend_UsesBackoffAndCanBeRetried()
    {
        var (_, messageId) = await CreateStatusMessageAsync();
        factory.EmailSender.FailWith = _ => new InvalidOperationException("SMTP unavailable");
        var attemptedAt = factory.Clock.GetUtcNow();

        Assert.Equal(1, await ProcessBatchAsync());

        var failed = await ReadMessageAsync(messageId);
        Assert.Equal(1, failed.Attempts);
        Assert.Contains("SMTP unavailable", failed.LastError);
        Assert.InRange(
            failed.NextAttemptAt!.Value,
            attemptedAt.AddSeconds(30),
            attemptedAt.AddSeconds(34));

        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(0, await ProcessBatchAsync());
        Assert.Single(factory.EmailSender.Attempts);

        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        factory.EmailSender.FailWith = _ => null;
        Assert.Equal(1, await ProcessBatchAsync());
        Assert.NotNull((await ReadMessageAsync(messageId)).ProcessedAt);
        Assert.Equal(2, factory.EmailSender.Attempts.Count);
    }

    [Fact]
    public async Task MaxAttempts_StopsRetryingMessage()
    {
        var (_, messageId) = await CreateStatusMessageAsync();
        factory.EmailSender.FailWith = _ => new InvalidOperationException("SMTP unavailable");

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            Assert.Equal(1, await ProcessBatchAsync());
            Assert.Equal(attempt, (await ReadMessageAsync(messageId)).Attempts);
            if (attempt < 3)
            {
                factory.Clock.Advance(TimeSpan.FromHours(1));
            }
        }

        var abandoned = await ReadMessageAsync(messageId);
        Assert.Null(abandoned.ProcessedAt);
        Assert.Null(abandoned.NextAttemptAt);
        Assert.Equal(0, await ProcessBatchAsync());
        Assert.Equal(3, factory.EmailSender.Attempts.Count);
    }

    [Fact]
    public async Task InvalidMessage_DoesNotPreventOtherMessagesInBatch()
    {
        var invalidId = await CreateRawMessageAsync("unsupported.message", "{}");
        var (_, validId) = await CreateStatusMessageAsync();

        Assert.Equal(2, await ProcessBatchAsync());

        var invalid = await ReadMessageAsync(invalidId);
        Assert.Equal(1, invalid.Attempts);
        Assert.Null(invalid.ProcessedAt);
        Assert.NotNull((await ReadMessageAsync(validId)).ProcessedAt);
        Assert.Single(factory.EmailSender.Sent);
    }

    [Fact]
    public async Task ConcurrentDispatcher_CannotLeaseMessageTwice()
    {
        await CreateStatusMessageAsync();
        var sendStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowSendToFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.EmailSender.BeforeSend = async (_, ct) =>
        {
            sendStarted.TrySetResult();
            await allowSendToFinish.Task.WaitAsync(ct);
        };

        var firstDispatcher = ProcessBatchAsync();
        await sendStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(0, await ProcessBatchAsync());

        allowSendToFinish.TrySetResult();
        Assert.Equal(1, await firstDispatcher);
    }

    [Fact]
    public async Task ExpiredLease_MakesMessageAvailableAgain()
    {
        var (_, messageId) = await CreateStatusMessageAsync();
        var leaseUntil = factory.Clock.GetUtcNow().AddSeconds(120);
        await factory.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE outbox_messages SET next_attempt_at = {leaseUntil} WHERE id = {messageId}"));

        Assert.Equal(0, await ProcessBatchAsync());

        factory.Clock.Advance(TimeSpan.FromSeconds(121));
        Assert.Equal(1, await ProcessBatchAsync());
        Assert.NotNull((await ReadMessageAsync(messageId)).ProcessedAt);
    }

    private async Task<(long ApplicationId, Guid MessageId)> CreateStatusMessageAsync(
        ApplicationStatus status = ApplicationStatus.Approved,
        string? reason = null)
    {
        var applicationId = await ApplicationFlow.CreateDraftInDbAsync(
            factory,
            SeedUsers.Student1,
            "Hồ sơ test");
        Guid messageId = default;
        await factory.WithDbAsync(async db =>
        {
            var application = await db.Applications.AsNoTracking().SingleAsync(a => a.Id == applicationId);
            var payload = JsonSerializer.Serialize(
                new StatusChangedPayload(
                    application.Id,
                    application.ApplicantId,
                    status.ToString(),
                    reason),
                JsonSerializerOptions.Web);
            var message = OutboxMessage.Create(
                OutboxMessageTypes.StatusChanged,
                payload,
                factory.Clock.GetUtcNow());
            db.OutboxMessages.Add(message);
            await db.SaveChangesAsync();
            messageId = message.Id;
        });

        return (applicationId, messageId);
    }

    private async Task<Guid> CreateRawMessageAsync(string type, string payload)
    {
        var message = OutboxMessage.Create(type, payload, factory.Clock.GetUtcNow());
        await factory.WithDbAsync(async db =>
        {
            db.OutboxMessages.Add(message);
            await db.SaveChangesAsync();
        });
        return message.Id;
    }

    private async Task<int> ProcessBatchAsync()
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IOutboxDispatcher>()
            .ProcessBatchAsync(CancellationToken.None);
    }

    private async Task<OutboxMessage> ReadMessageAsync(Guid id)
    {
        OutboxMessage? message = null;
        await factory.WithDbAsync(async db => message = await db.OutboxMessages
            .AsNoTracking()
            .SingleAsync(m => m.Id == id));
        return message!;
    }
}
