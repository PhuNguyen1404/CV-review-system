namespace CvReview.Api.Features.Workflow;

public sealed record ApproveRequest(uint RowVersion, string? Comment);

// Reason is nullable on purpose: a missing one must reach the domain and answer 422 reason_required.
public sealed record ReasonRequest(uint RowVersion, string? Reason);
