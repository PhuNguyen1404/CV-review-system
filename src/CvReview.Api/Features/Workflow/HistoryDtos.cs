namespace CvReview.Api.Features.Workflow;

public sealed record AuditEntryDto(
    long Id,
    string Action,
    string? FromStatus,
    string ToStatus,
    long ActorId,
    string? Detail,
    DateTimeOffset CreatedAt);
