namespace CvReview.Api.Outbox;

public sealed record StatusChangedPayload(
    long ApplicationId,
    long ApplicantId,
    string ToStatus,
    string? Reason);
