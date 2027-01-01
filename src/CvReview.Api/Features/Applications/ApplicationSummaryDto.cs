namespace CvReview.Api.Features.Applications;

public sealed record ApplicationSummaryDto(
    long Id,
    string Title,
    string Status,
    int? CurrentStepOrder,
    long? AssigneeId,
    int Round,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? SubmittedAt);
