using static CvReview.Domain.Tests.DomainTestData;

namespace CvReview.Domain.Tests;

public sealed class ApplicationSubmitTests
{
    [Fact]
    public void Submit_moves_draft_to_first_step()
    {
        var app = WithDocument(NewDraft());

        app.Submit(1, Step1, Later);

        Assert.Equal(ApplicationStatus.Submitted, app.Status);
        Assert.Equal(Step1.Id, app.CurrentStepId);
        Assert.Equal(1, app.Round);
        Assert.Equal(Later, app.SubmittedAt);
        Assert.Equal(Later, app.UpdatedAt);
        Assert.Null(app.AssigneeId);
    }

    [Fact]
    public void Submit_without_documents_is_refused()
    {
        var app = NewDraft();

        var error = Assert.Throws<DomainException>(() => app.Submit(1, Step1, Later));

        Assert.Equal(DomainErrors.NoDocuments, error.Code);
        AssertNotSubmitted(app);
    }

    [Fact]
    public void Submit_by_another_user_is_refused()
    {
        var app = WithDocument(NewDraft());

        var error = Assert.Throws<DomainException>(() => app.Submit(2, Step1, Later));

        Assert.Equal(DomainErrors.NotApplicant, error.Code);
        AssertNotSubmitted(app);
    }

    [Fact]
    public void Submit_twice_is_refused()
    {
        var app = WithDocument(NewDraft());
        app.Submit(1, Step1, Now);

        var error = Assert.Throws<DomainException>(() => app.Submit(1, Step1, Later));

        Assert.Equal(DomainErrors.InvalidTransition, error.Code);
        Assert.Equal(ApplicationStatus.Submitted, app.Status);
        Assert.Equal(Now, app.UpdatedAt);
        Assert.Equal(Now, app.SubmittedAt);
        Assert.Equal(1, app.Round);
    }

    [Theory]
    [InlineData(ApplicationStatus.Submitted, DomainErrors.InvalidTransition)]
    [InlineData(ApplicationStatus.InReview, DomainErrors.InvalidTransition)]
    [InlineData(ApplicationStatus.NeedsInfo, DomainErrors.InvalidTransition)]
    [InlineData(ApplicationStatus.Approved, DomainErrors.ApplicationClosed)]
    [InlineData(ApplicationStatus.Rejected, DomainErrors.ApplicationClosed)]
    public void Submit_is_only_allowed_from_Draft(ApplicationStatus status, string code)
    {
        var app = InStatus(status);
        var stepBefore = app.CurrentStepId;

        // The wrong actor proves that the status is checked first.
        var error = Assert.Throws<DomainException>(() => app.Submit(2, Step1, Later));

        Assert.Equal(code, error.Code);
        Assert.Equal(status, app.Status);
        Assert.Equal(Now, app.UpdatedAt);
        Assert.Equal(stepBefore, app.CurrentStepId);
    }

    [Fact]
    public void Submit_with_a_step_of_another_type_is_a_programming_error()
    {
        var app = WithDocument(NewDraft());
        var foreignStep = new WorkflowStep(9, 2, 1, "Other", UserRole.Lecturer);

        Assert.Throws<ArgumentException>(() => app.Submit(1, foreignStep, Later));

        AssertNotSubmitted(app);
    }

    private static void AssertNotSubmitted(Application app)
    {
        Assert.Equal(ApplicationStatus.Draft, app.Status);
        Assert.Equal(Now, app.UpdatedAt);
        Assert.Null(app.CurrentStepId);
        Assert.Null(app.SubmittedAt);
        Assert.Equal(0, app.Round);
    }
}
