using System.Text.Json;
using CvReview.Api.Data;
using CvReview.Api.Outbox;
using CvReview.Domain;

namespace CvReview.Api.Features.Workflow;

/// <summary>The only place that records the effects of a status transition. The caller saves.</summary>
public sealed class TransitionRecorder(AppDbContext db) : IUseCase
{
    // now is the instant the caller passed to the domain method: the audit row then carries the same time
    // as UpdatedAt and Review.CreatedAt of the same transition.
    public void Record(
        Application app,
        ApplicationStatus fromStatus,
        long actorId,
        string action,
        DateTimeOffset now,
        string? detail = null,
        Review? review = null)
    {
        db.AuditLogs.Add(AuditLog.Record(app, actorId, action, fromStatus, now, detail));
        if (review is not null)
        {
            db.Reviews.Add(review);
        }

        if (app.Status is ApplicationStatus.Approved or ApplicationStatus.Rejected or ApplicationStatus.NeedsInfo)
        {
            var payload = new StatusChangedPayload(
                app.Id,
                app.ApplicantId,
                app.Status.ToString(),
                app.Status == ApplicationStatus.Approved ? null : detail);
            db.OutboxMessages.Add(OutboxMessage.Create(
                OutboxMessageTypes.StatusChanged,
                JsonSerializer.Serialize(payload, JsonSerializerOptions.Web),
                now));
        }
    }
}
