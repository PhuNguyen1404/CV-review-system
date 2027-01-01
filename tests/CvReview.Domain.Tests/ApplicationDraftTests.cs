using static CvReview.Domain.Tests.DomainTestData;

namespace CvReview.Domain.Tests;

public sealed class ApplicationDraftTests
{
    [Fact]
    public void Create_returns_draft_with_trimmed_title()
    {
        var app = Application.Create(1, 1, "  Học bổng A  ", "{}", Now);

        Assert.Equal(1, app.ApplicantId);
        Assert.Equal(1, app.ApplicationTypeId);
        Assert.Equal(ApplicationStatus.Draft, app.Status);
        Assert.Equal(0, app.Round);
        Assert.Null(app.CurrentStepId);
        Assert.Null(app.AssigneeId);
        Assert.Null(app.SubmittedAt);
        Assert.Equal("Học bổng A", app.Title);
        Assert.Equal("{}", app.FormData);
        Assert.Equal(Now, app.CreatedAt);
        Assert.Equal(Now, app.UpdatedAt);
        Assert.Empty(app.Documents);
    }

    [Fact]
    public void Create_accepts_title_of_max_length()
    {
        var app = Application.Create(1, 1, new string('a', Application.MaxTitleLength), "{}", Now);

        Assert.Equal(Application.MaxTitleLength, app.Title.Length);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("   ", 0)]
    [InlineData("a", 201)]
    public void Create_rejects_invalid_title(string title, int repeatTo)
    {
        var value = repeatTo > 0 ? new string(title[0], repeatTo) : title;

        var error = Assert.Throws<DomainException>(() => Application.Create(1, 1, value, "{}", Now));

        Assert.Equal(DomainErrors.InvalidInput, error.Code);
    }

    [Fact]
    public void Create_rejects_null_form_data()
    {
        Assert.Throws<ArgumentNullException>(() => Application.Create(1, 1, "A", null!, Now));
    }

    [Theory]
    [InlineData(ApplicationStatus.Draft)]
    [InlineData(ApplicationStatus.NeedsInfo)]
    public void UpdateDraft_changes_title_and_form_data(ApplicationStatus status)
    {
        var app = NewDraft();
        ForceStatus(app, status);

        app.UpdateDraft(1, "  Mới  ", "{\"gpa\":3.5}", Later);

        Assert.Equal("Mới", app.Title);
        Assert.Equal("{\"gpa\":3.5}", app.FormData);
        Assert.Equal(Later, app.UpdatedAt);
        Assert.Equal(Now, app.CreatedAt);
        Assert.Equal(status, app.Status);
    }

    [Fact]
    public void UpdateDraft_rejects_invalid_title_without_changes()
    {
        var app = NewDraft();

        var error = Assert.Throws<DomainException>(() => app.UpdateDraft(1, " ", "{\"gpa\":1}", Later));

        Assert.Equal(DomainErrors.InvalidInput, error.Code);
        Assert.Equal("Học bổng A", app.Title);
        Assert.Equal("{}", app.FormData);
        AssertUnchanged(app, ApplicationStatus.Draft);
    }

    [Theory]
    [InlineData(ApplicationStatus.Submitted, DomainErrors.InvalidTransition)]
    [InlineData(ApplicationStatus.InReview, DomainErrors.InvalidTransition)]
    [InlineData(ApplicationStatus.Approved, DomainErrors.ApplicationClosed)]
    [InlineData(ApplicationStatus.Rejected, DomainErrors.ApplicationClosed)]
    public void Editing_methods_are_refused_outside_Draft_and_NeedsInfo(ApplicationStatus status, string code)
    {
        var app = WithDocument(NewDraft());
        var document = app.Documents[0];
        ForceStatus(app, status);

        // The wrong actor and bad data prove that the status is checked first.
        Action[] actions =
        [
            () => app.UpdateDraft(2, "", "{}", Later),
            () => app.AddDocument(2, "a.pdf", "b.pdf", "application/pdf", 1, Later),
            () => app.RemoveDocument(2, 999, Later)
        ];

        foreach (var action in actions)
        {
            Assert.Equal(code, Assert.Throws<DomainException>(action).Code);
        }

        Assert.Equal("Học bổng A", app.Title);
        Assert.Same(document, Assert.Single(app.Documents));
        AssertUnchanged(app, status);
    }

    [Fact]
    public void UpdateDraft_by_another_user_is_refused()
    {
        var app = NewDraft();

        var error = Assert.Throws<DomainException>(() => app.UpdateDraft(2, "Mới", "{}", Later));

        Assert.Equal(DomainErrors.NotApplicant, error.Code);
        Assert.Equal("Học bổng A", app.Title);
        AssertUnchanged(app, ApplicationStatus.Draft);
    }

    [Fact]
    public void AddDocument_sets_document_fields()
    {
        var app = NewDraft();
        ForceId(app, 42);

        var document = app.AddDocument(1, "bang diem.pdf", "stored.pdf", "application/pdf", 123, Later);

        Assert.Same(document, Assert.Single(app.Documents));
        Assert.Equal(42, document.ApplicationId);
        Assert.Equal("bang diem.pdf", document.OriginalFileName);
        Assert.Equal("stored.pdf", document.StoredFileName);
        Assert.Equal("application/pdf", document.ContentType);
        Assert.Equal(123, document.SizeBytes);
        Assert.Equal(1, document.UploadedById);
        Assert.Equal(Later, document.UploadedAt);
        Assert.Equal(Later, app.UpdatedAt);
    }

    [Fact]
    public void AddDocument_allows_ten_and_refuses_the_eleventh()
    {
        var app = NewDraft();
        for (var i = 0; i < 10; i++)
        {
            WithDocument(app);
        }

        var error = Assert.Throws<DomainException>(
            () => app.AddDocument(1, "a.pdf", "b.pdf", "application/pdf", 1, Later));

        Assert.Equal(DomainErrors.TooManyDocuments, error.Code);
        Assert.Equal(10, app.Documents.Count);
        AssertUnchanged(app, ApplicationStatus.Draft);
    }

    [Fact]
    public void AddDocument_by_another_user_is_refused()
    {
        var app = NewDraft();

        var error = Assert.Throws<DomainException>(
            () => app.AddDocument(2, "a.pdf", "b.pdf", "application/pdf", 1, Later));

        Assert.Equal(DomainErrors.NotApplicant, error.Code);
        Assert.Empty(app.Documents);
        AssertUnchanged(app, ApplicationStatus.Draft);
    }

    [Fact]
    public void RemoveDocument_returns_the_removed_document()
    {
        var app = WithDocument(NewDraft());
        var document = app.Documents[0];
        ForceId(document, 5);

        var removed = app.RemoveDocument(1, 5, Later);

        Assert.Same(document, removed);
        Assert.Empty(app.Documents);
        Assert.Equal(Later, app.UpdatedAt);
    }

    [Fact]
    public void RemoveDocument_with_unknown_id_is_refused()
    {
        var app = WithDocument(NewDraft());

        var error = Assert.Throws<DomainException>(() => app.RemoveDocument(1, 999, Later));

        Assert.Equal(DomainErrors.DocumentNotFound, error.Code);
        Assert.Single(app.Documents);
        AssertUnchanged(app, ApplicationStatus.Draft);
    }

    [Fact]
    public void RemoveDocument_by_another_user_is_refused()
    {
        var app = WithDocument(NewDraft());
        ForceId(app.Documents[0], 5);

        var error = Assert.Throws<DomainException>(() => app.RemoveDocument(2, 5, Later));

        Assert.Equal(DomainErrors.NotApplicant, error.Code);
        Assert.Single(app.Documents);
        AssertUnchanged(app, ApplicationStatus.Draft);
    }

    private static void AssertUnchanged(Application app, ApplicationStatus status)
    {
        Assert.Equal(status, app.Status);
        Assert.Equal(Now, app.UpdatedAt);
    }
}
