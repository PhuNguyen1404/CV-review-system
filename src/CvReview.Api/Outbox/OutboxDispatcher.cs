using CvReview.Api.Data;
using CvReview.Api.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CvReview.Api.Outbox;

public sealed class OutboxDispatcher(
    AppDbContext db,
    IEmailSender sender,
    StatusEmailComposer composer,
    IOptions<OutboxOptions> options,
    IOptions<EmailOptions> emailOptions,
    TimeProvider clock,
    ILogger<OutboxDispatcher> logger) : IOutboxDispatcher
{
    public async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        var leaseUntil = now.AddSeconds(settings.LeaseSeconds);
        var batch = await db.OutboxMessages.FromSql($"""
            UPDATE outbox_messages SET next_attempt_at = {leaseUntil}
            WHERE id IN (SELECT id FROM outbox_messages
                         WHERE processed_at IS NULL AND next_attempt_at IS NOT NULL AND next_attempt_at <= {now}
                         ORDER BY created_at, id LIMIT {settings.BatchSize}
                         FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).ToListAsync(ct);

        foreach (var message in batch)
        {
            try
            {
                var email = await composer.ComposeAsync(db, message, ct);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(emailOptions.Value.TimeoutSeconds));
                await sender.SendAsync(email, timeout.Token);
                message.MarkProcessed(clock.GetUtcNow());
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                var attempts = message.Attempts + 1;
                var nextAttemptAt = GetNextAttemptAt(attempts, clock.GetUtcNow(), settings);
                message.MarkFailed($"{ex.GetType().Name}: {ex.Message}", nextAttemptAt);

                if (nextAttemptAt is null)
                {
                    logger.LogError(
                        "Outbox message {MessageId} gave up after {Attempts} attempts",
                        message.Id,
                        attempts);
                }
                else
                {
                    logger.LogWarning(
                        "Outbox message {MessageId} failed (attempt {Attempts})",
                        message.Id,
                        attempts);
                }
            }

            await db.SaveChangesAsync(ct);
        }

        return batch.Count;
    }

    private static DateTimeOffset? GetNextAttemptAt(int attempts, DateTimeOffset now, OutboxOptions settings)
    {
        if (attempts >= settings.MaxAttempts)
        {
            return null;
        }

        var exponentialDelay = settings.BaseDelaySeconds * Math.Pow(2, attempts - 1);
        var delaySeconds = Math.Min(exponentialDelay, settings.MaxDelaySeconds);
        var jitterSeconds = delaySeconds * Random.Shared.NextDouble() * 0.1;
        return now.AddSeconds(delaySeconds + jitterSeconds);
    }
}
