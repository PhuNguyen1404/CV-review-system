namespace CvReview.Domain;

public sealed class AuditLog
{
    private const int MaxDetailLength = 2000;

    public long Id { get; private set; }
    public long ApplicationId { get; private set; }
    public Application? Application { get; private set; }
    public long ActorId { get; private set; }
    public string Action { get; private set; } = null!;
    public ApplicationStatus? FromStatus { get; private set; }
    public ApplicationStatus ToStatus { get; private set; }
    public string? Detail { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    // For EF Core materialization.
    private AuditLog()
    {
    }

    public static AuditLog Record(
        Application app,
        long actorId,
        string action,
        ApplicationStatus? fromStatus,
        DateTimeOffset now,
        string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(app);

        return new AuditLog
        {
            ApplicationId = app.Id,
            Application = app,
            ActorId = actorId,
            Action = action,
            FromStatus = fromStatus,
            ToStatus = app.Status,
            Detail = Truncate(detail),
            CreatedAt = now
        };
    }

    private static string? Truncate(string? detail)
    {
        if (detail is null || detail.Length <= MaxDetailLength)
        {
            return detail;
        }

        // Do not cut a surrogate pair in half: a lone surrogate is not valid text for the database.
        var length = char.IsHighSurrogate(detail[MaxDetailLength - 1]) ? MaxDetailLength - 1 : MaxDetailLength;
        return detail[..length];
    }
}
