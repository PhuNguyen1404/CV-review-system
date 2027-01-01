using CvReview.Domain;

namespace CvReview.Api.Features.Applications;

public sealed record ApplicationStateDto(
    long Id,
    string Status,
    int? CurrentStepOrder,
    long? AssigneeId,
    int Round,
    uint RowVersion);

public sealed record RowVersionRequest(uint RowVersion);

public sealed record DocumentDto(long Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset UploadedAt)
{
    public static DocumentDto From(Document d) =>
        new(d.Id, d.OriginalFileName, d.ContentType, d.SizeBytes, d.UploadedAt);
}
