namespace CvReview.Domain;

public sealed class Application
{
    public const int MaxDocuments = 10;
    public const int MaxTitleLength = 200;
    public const int MaxReasonLength = 2000;

    private readonly List<Document> _documents = [];

    public long Id { get; private set; }
    public int ApplicationTypeId { get; private set; }
    public long ApplicantId { get; private set; }
    public string Title { get; private set; } = null!;
    public string FormData { get; private set; } = null!;
    public ApplicationStatus Status { get; private set; }
    public int? CurrentStepId { get; private set; }
    public long? AssigneeId { get; private set; }
    public int Round { get; private set; }

    // Assigned by the database (PostgreSQL xmin), never by the domain.
    public uint Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public IReadOnlyList<Document> Documents => _documents;

    // For EF Core materialization.
    private Application()
    {
    }

    public static Application Create(
        long applicantId,
        int applicationTypeId,
        string title,
        string formDataJson,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(formDataJson);

        return new Application
        {
            ApplicantId = applicantId,
            ApplicationTypeId = applicationTypeId,
            Title = NormalizeTitle(title),
            FormData = formDataJson,
            Status = ApplicationStatus.Draft,
            Round = 0,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void UpdateDraft(long actorId, string title, string formDataJson, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(formDataJson);
        EnsureEditableBy(actorId);
        var normalizedTitle = NormalizeTitle(title);

        Title = normalizedTitle;
        FormData = formDataJson;
        UpdatedAt = now;
    }

    public Document AddDocument(
        long actorId,
        string originalFileName,
        string storedFileName,
        string contentType,
        long sizeBytes,
        DateTimeOffset now)
    {
        EnsureEditableBy(actorId);
        if (_documents.Count >= MaxDocuments)
        {
            throw new DomainException(
                DomainErrors.TooManyDocuments,
                $"An application can have at most {MaxDocuments} documents.");
        }

        var document = new Document(Id, originalFileName, storedFileName, contentType, sizeBytes, actorId, now);
        _documents.Add(document);
        UpdatedAt = now;
        return document;
    }

    public Document RemoveDocument(long actorId, long documentId, DateTimeOffset now)
    {
        EnsureEditableBy(actorId);
        var document = _documents.Find(d => d.Id == documentId)
            ?? throw new DomainException(DomainErrors.DocumentNotFound, "Document not found.");

        _documents.Remove(document);
        UpdatedAt = now;
        return document;
    }

    public void Submit(long actorId, WorkflowStep firstStep, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(firstStep);
        if (firstStep.ApplicationTypeId != ApplicationTypeId)
        {
            throw new ArgumentException("The step belongs to another application type.", nameof(firstStep));
        }

        EnsureNotClosed();
        if (Status != ApplicationStatus.Draft)
        {
            throw new DomainException(DomainErrors.InvalidTransition, "Only Draft applications can be submitted.");
        }

        EnsureApplicant(actorId);
        if (_documents.Count == 0)
        {
            throw new DomainException(DomainErrors.NoDocuments, "At least one document is required.");
        }

        Status = ApplicationStatus.Submitted;
        CurrentStepId = firstStep.Id;
        Round = 1;
        SubmittedAt = now;
        UpdatedAt = now;
    }

    private static string NormalizeTitle(string title)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxTitleLength)
        {
            throw new DomainException(
                DomainErrors.InvalidInput,
                $"Title must be between 1 and {MaxTitleLength} characters.");
        }

        return trimmed;
    }

    private void EnsureEditableBy(long actorId)
    {
        EnsureNotClosed();
        if (Status is not (ApplicationStatus.Draft or ApplicationStatus.NeedsInfo))
        {
            throw new DomainException(
                DomainErrors.InvalidTransition,
                "Only Draft or NeedsInfo applications can be edited.");
        }

        EnsureApplicant(actorId);
    }

    private void EnsureNotClosed()
    {
        if (Status is ApplicationStatus.Approved or ApplicationStatus.Rejected)
        {
            throw new DomainException(DomainErrors.ApplicationClosed, "The application is closed.");
        }
    }

    private void EnsureApplicant(long actorId)
    {
        if (actorId != ApplicantId)
        {
            throw new DomainException(DomainErrors.NotApplicant, "Only the applicant can do this.");
        }
    }
}
