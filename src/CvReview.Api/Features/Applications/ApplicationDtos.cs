using System.Text.Json;

namespace CvReview.Api.Features.Applications;

// Nullable on purpose: a missing field must reach the use case and answer 422, not 400 from model binding.
public sealed record CreateApplicationRequest(string? TypeCode, string? Title, JsonElement? FormData);

public sealed record UpdateApplicationRequest(string? Title, JsonElement? FormData, uint RowVersion);

public sealed record ApplicationDetailDto(
    long Id,
    string TypeCode,
    long ApplicantId,
    string Title,
    JsonElement FormData,
    string Status,
    int? CurrentStepOrder,
    string? CurrentStepName,
    long? AssigneeId,
    int Round,
    uint RowVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? SubmittedAt,
    IReadOnlyList<DocumentDto> Documents);
