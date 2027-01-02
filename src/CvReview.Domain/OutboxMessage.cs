namespace CvReview.Domain;

public sealed class OutboxMessage
{
    public const int MaxTypeLength = 100;
    public const int MaxLastErrorLength = 1000;

    public Guid Id { get; private set; }
    public string Type { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public string? LastError { get; private set; }

    private OutboxMessage()
    {
    }

    public static OutboxMessage Create(string type, string payloadJson, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentNullException.ThrowIfNull(payloadJson);

        if (type.Length > MaxTypeLength)
        {
            throw new ArgumentOutOfRangeException(nameof(type), $"Type must be at most {MaxTypeLength} characters.");
        }

        return new OutboxMessage
        {
            Id = Guid.CreateVersion7(now),
            Type = type,
            Payload = payloadJson,
            CreatedAt = now,
            NextAttemptAt = now
        };
    }

    public void MarkProcessed(DateTimeOffset now)
    {
        ProcessedAt = now;
        NextAttemptAt = null;
        LastError = null;
    }

    public void MarkFailed(string error, DateTimeOffset? nextAttemptAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);

        Attempts += 1;
        LastError = error.Length <= MaxLastErrorLength
            ? error
            : error[..MaxLastErrorLength];
        NextAttemptAt = nextAttemptAt;
    }
}
