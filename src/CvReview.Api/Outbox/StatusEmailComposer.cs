using System.Text.Json;
using CvReview.Api.Data;
using CvReview.Api.Email;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Outbox;

public sealed class StatusEmailComposer
{
    public async Task<EmailMessage> ComposeAsync(AppDbContext db, OutboxMessage message, CancellationToken ct)
    {
        if (message.Type != OutboxMessageTypes.StatusChanged)
        {
            throw new InvalidOperationException($"Unsupported outbox message type '{message.Type}'.");
        }

        StatusChangedPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<StatusChangedPayload>(message.Payload, JsonSerializerOptions.Web);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("The outbox message payload is invalid.", ex);
        }

        if (payload is null
            || payload.ApplicationId <= 0
            || payload.ApplicantId <= 0
            || string.IsNullOrWhiteSpace(payload.ToStatus))
        {
            throw new InvalidOperationException("The outbox message payload is incomplete.");
        }

        if (!Enum.TryParse<ApplicationStatus>(payload.ToStatus, ignoreCase: false, out var status)
            || status is not (ApplicationStatus.Approved or ApplicationStatus.Rejected or ApplicationStatus.NeedsInfo))
        {
            throw new InvalidOperationException($"Unsupported application status '{payload.ToStatus}'.");
        }

        if ((status is ApplicationStatus.Rejected or ApplicationStatus.NeedsInfo)
            && string.IsNullOrWhiteSpace(payload.Reason))
        {
            throw new InvalidOperationException("The outbox message is missing a required reason.");
        }

        var applicant = await (
            from application in db.Applications.AsNoTracking()
            join user in db.Users.AsNoTracking() on application.ApplicantId equals user.Id
            where application.Id == payload.ApplicationId && user.Id == payload.ApplicantId
            select new { application.Title, user.Email })
            .SingleOrDefaultAsync(ct);

        if (applicant is null)
        {
            throw new InvalidOperationException("The outbox application or applicant was not found.");
        }

        var (subject, body) = status switch
        {
            ApplicationStatus.Approved =>
                ($"Hồ sơ #{payload.ApplicationId} đã được duyệt",
                    $"Hồ sơ \"{applicant.Title}\" của bạn đã được duyệt."),
            ApplicationStatus.Rejected =>
                ($"Hồ sơ #{payload.ApplicationId} bị từ chối",
                    $"Hồ sơ \"{applicant.Title}\" của bạn bị từ chối. Lý do: {payload.Reason!.Trim()}"),
            ApplicationStatus.NeedsInfo =>
                ($"Hồ sơ #{payload.ApplicationId} cần bổ sung",
                    $"Hồ sơ \"{applicant.Title}\" cần bổ sung. Lý do: {payload.Reason!.Trim()}{Environment.NewLine}" +
                    "Vui lòng cập nhật hồ sơ và nộp lại."),
            _ => throw new InvalidOperationException($"Unsupported application status '{payload.ToStatus}'.")
        };

        return new EmailMessage(
            applicant.Email,
            subject,
            body,
            $"{message.Id}@cvreview.local");
    }
}
