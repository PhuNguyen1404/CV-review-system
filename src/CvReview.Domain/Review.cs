namespace CvReview.Domain;

public sealed class Review
{
    public long Id { get; private set; }
    public long ApplicationId { get; private set; }
    public Application? Application { get; private set; }
    public int StepId { get; private set; }
    public int Round { get; private set; }
    public long ReviewerId { get; private set; }
    public ReviewDecision Decision { get; private set; }
    public string? Comment { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    // For EF Core materialization.
    private Review()
    {
    }

    public static Review Record(
        Application app,
        int stepId,
        long reviewerId,
        ReviewDecision decision,
        string? comment,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(app);

        return new Review
        {
            ApplicationId = app.Id,
            Application = app,
            StepId = stepId,
            Round = app.Round,
            ReviewerId = reviewerId,
            Decision = decision,
            Comment = Normalize(comment),
            CreatedAt = now
        };
    }

    private static string? Normalize(string? comment)
    {
        var trimmed = comment?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        const int max = Application.MaxReasonLength;
        if (trimmed.Length <= max)
        {
            return trimmed;
        }

        // Do not cut a surrogate pair in half: a lone surrogate is not valid text for the database.
        var length = char.IsHighSurrogate(trimmed[max - 1]) ? max - 1 : max;
        return trimmed[..length];
    }
}
