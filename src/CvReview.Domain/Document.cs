namespace CvReview.Domain;

public sealed class Document
{
    public long Id { get; private set; }
    public long ApplicationId { get; private set; }
    public string OriginalFileName { get; private set; } = null!;
    public string StoredFileName { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public long SizeBytes { get; private set; }
    public long UploadedById { get; private set; }
    public DateTimeOffset UploadedAt { get; private set; }

    // For EF Core materialization.
    private Document()
    {
    }

    internal Document(
        long applicationId,
        string originalFileName,
        string storedFileName,
        string contentType,
        long sizeBytes,
        long uploadedById,
        DateTimeOffset uploadedAt)
    {
        ApplicationId = applicationId;
        OriginalFileName = originalFileName;
        StoredFileName = storedFileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        UploadedById = uploadedById;
        UploadedAt = uploadedAt;
    }
}
