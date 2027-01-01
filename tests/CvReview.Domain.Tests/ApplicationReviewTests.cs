using static CvReview.Domain.Tests.DomainTestData;

namespace CvReview.Domain.Tests;

public sealed class ApplicationReviewTests
{
    private const long OtherLecturerId = 101;

    // TC-20
    [Fact]
    public void Claim_moves_submitted_application_to_InReview()
    {
        var app = InStatus(ApplicationStatus.Submitted);

        app.Claim(LecturerId, UserRole.Lecturer, Step1, Later);

        Assert.Equal(ApplicationStatus.InReview, app.Status);
        Assert.Equal(LecturerId, app.AssigneeId);
        Assert.Equal(Step1.Id, app.CurrentStepId);
        Assert.Equal(Later, app.UpdatedAt);
    }

    // TC-21
    [Fact]
    public void Claim_with_the_wrong_role_is_refused()
    {
        var app = InStatus(ApplicationStatus.Submitted);

        AssertRefused(app, DomainErrors.WrongRole, () => app.Claim(DeanId, UserRole.Dean, Step1, Later));
    }

    // TC-22
    [Fact]
    public void Claim_of_own_application_is_refused()
    {
        var app = WithDocument(NewDraft(7));
        app.Submit(7, Step1, Now);

        AssertRefused(app, DomainErrors.OwnApplication, () => app.Claim(7, UserRole.Lecturer, Step1, Later));
    }

    [Fact]
    public void Claim_checks_the_role_before_ownership()
    {
        var app = WithDocument(NewDraft(7));
        app.Submit(7, Step1, Now);

        AssertRefused(app, DomainErrors.WrongRole, () => app.Claim(7, UserRole.Dean, Step1, Later));
    }

    // TC-23
    [Fact]
    public void Claim_of_an_already_claimed_application_is_refused()
    {
        var app = InStatus(ApplicationStatus.InReview);

        AssertRefused(
            app,
            DomainErrors.InvalidTransition,
            () => app.Claim(OtherLecturerId, UserRole.Lecturer, Step1, Later));
        Assert.Equal(LecturerId, app.AssigneeId);
    }

    [Fact]
    public void Claim_with_a_step_other_than_the_current_one_is_a_programming_error()
    {
        var app = InStatus(ApplicationStatus.Submitted);

        Assert.Throws<ArgumentException>(() => app.Claim(DeanId, UserRole.Dean, Step2, Later));

        Assert.Equal(ApplicationStatus.Submitted, app.Status);
        Assert.Null(app.AssigneeId);
        Assert.Equal(Now, app.UpdatedAt);
    }

    // TC-24
    [Fact]
    public void Approve_moves_to_the_next_step_in_workflow_order()
    {
        var app = InStatus(ApplicationStatus.InReview);

        app.Approve(LecturerId, [Step2, Step1], Later);

        Assert.Equal(ApplicationStatus.Submitted, app.Status);
        Assert.Equal(Step2.Id, app.CurrentStepId);
        Assert.Null(app.AssigneeId);
        Assert.Equal(1, app.Round);
        Assert.Equal(Later, app.UpdatedAt);
    }

    // TC-25
    [Fact]
    public void Approve_of_the_last_step_approves_the_application()
    {
        var app = InStatus(ApplicationStatus.InReview, atStep: 2);

        app.Approve(DeanId, WorkflowSteps, Later);

        Assert.Equal(ApplicationStatus.Approved, app.Status);
        Assert.Null(app.AssigneeId);
        Assert.Equal(Later, app.UpdatedAt);
    }

    [Fact]
    public void Approve_with_a_step_of_another_type_is_a_programming_error()
    {
        var app = InStatus(ApplicationStatus.InReview);
        var foreignStep = new WorkflowStep(9, 2, 2, "Other", UserRole.Dean);

        Assert.Throws<ArgumentException>(() => app.Approve(LecturerId, [Step1, foreignStep], Later));

        Assert.Equal(ApplicationStatus.InReview, app.Status);
        Assert.Equal(LecturerId, app.AssigneeId);
        Assert.Equal(Step1.Id, app.CurrentStepId);
        Assert.Equal(Now, app.UpdatedAt);
    }

    [Fact]
    public void Approve_refuses_a_workflow_that_does_not_contain_the_current_step()
    {
        var app = InStatus(ApplicationStatus.InReview);

        Assert.Throws<ArgumentException>(() => app.Approve(LecturerId, [Step2], Later));

        Assert.Equal(ApplicationStatus.InReview, app.Status);
        Assert.Equal(LecturerId, app.AssigneeId);
        Assert.Equal(Step1.Id, app.CurrentStepId);
        Assert.Equal(Now, app.UpdatedAt);
    }

    // TC-26
    [Fact]
    public void Decisions_by_someone_other_than_the_assignee_are_refused()
    {
        var app = InStatus(ApplicationStatus.InReview);

        // The empty reason proves that the actor is checked before the data.
        AssertRefused(app, DomainErrors.NotAssignee, () => app.Approve(OtherLecturerId, WorkflowSteps, Later));
        AssertRefused(app, DomainErrors.NotAssignee, () => app.Reject(OtherLecturerId, "", Later));
        AssertRefused(app, DomainErrors.NotAssignee, () => app.RequestInfo(OtherLecturerId, "", Later));
    }

    // TC-27
    [Fact]
    public void Reject_closes_the_application()
    {
        var app = InStatus(ApplicationStatus.InReview);

        app.Reject(LecturerId, "  Thiếu bảng điểm  ", Later);

        Assert.Equal(ApplicationStatus.Rejected, app.Status);
        Assert.Null(app.AssigneeId);
        Assert.Equal(Later, app.UpdatedAt);
    }

    // TC-28
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Reject_and_RequestInfo_require_a_reason(string? reason)
    {
        var app = InStatus(ApplicationStatus.InReview);

        AssertRefused(app, DomainErrors.ReasonRequired, () => app.Reject(LecturerId, reason, Later));
        AssertRefused(app, DomainErrors.ReasonRequired, () => app.RequestInfo(LecturerId, reason, Later));
    }

    // TC-28
    [Fact]
    public void Reject_and_RequestInfo_refuse_a_reason_that_is_too_long()
    {
        var app = InStatus(ApplicationStatus.InReview);
        var reason = new string('a', 2001);

        AssertRefused(app, DomainErrors.InvalidInput, () => app.Reject(LecturerId, reason, Later));
        AssertRefused(app, DomainErrors.InvalidInput, () => app.RequestInfo(LecturerId, reason, Later));
    }

    [Fact]
    public void Reason_length_is_measured_after_trimming()
    {
        var app = InStatus(ApplicationStatus.InReview);

        app.Reject(LecturerId, $"  {new string('a', 2000)}  ", Later);

        Assert.Equal(ApplicationStatus.Rejected, app.Status);
    }

    // TC-29
    [Fact]
    public void RequestInfo_keeps_the_current_step()
    {
        var app = InStatus(ApplicationStatus.InReview, atStep: 2);

        app.RequestInfo(DeanId, "Bổ sung CV", Later);

        Assert.Equal(ApplicationStatus.NeedsInfo, app.Status);
        Assert.Equal(Step2.Id, app.CurrentStepId);
        Assert.Null(app.AssigneeId);
        Assert.Equal(Later, app.UpdatedAt);
    }

    // TC-30
    [Fact]
    public void Applicant_can_edit_while_NeedsInfo()
    {
        var app = InStatus(ApplicationStatus.NeedsInfo);
        ForceId(app.Documents[0], 5);

        app.UpdateDraft(1, "Đã sửa", "{\"gpa\":3.6}", Later);
        var added = app.AddDocument(1, "cv.pdf", "cv-stored.pdf", "application/pdf", 10, Later);
        app.RemoveDocument(1, 5, Later);

        Assert.Equal("Đã sửa", app.Title);
        Assert.Equal("{\"gpa\":3.6}", app.FormData);
        Assert.Same(added, Assert.Single(app.Documents));
        Assert.Equal(ApplicationStatus.NeedsInfo, app.Status);
        Assert.Equal(Later, app.UpdatedAt);
    }

    // TC-31
    [Fact]
    public void Resubmit_returns_to_the_same_step_in_a_new_round()
    {
        var app = InStatus(ApplicationStatus.NeedsInfo, atStep: 2);
        Assert.Equal(1, app.Round);

        app.Resubmit(1, Later);

        Assert.Equal(ApplicationStatus.Submitted, app.Status);
        Assert.Equal(Step2.Id, app.CurrentStepId);
        Assert.Equal(2, app.Round);
        Assert.Null(app.AssigneeId);
        Assert.Equal(Now, app.SubmittedAt);
        Assert.Equal(Later, app.UpdatedAt);
    }

    // TC-32
    [Fact]
    public void Resubmit_without_documents_is_refused()
    {
        var app = InStatus(ApplicationStatus.NeedsInfo);
        app.RemoveDocument(1, app.Documents[0].Id, Now);

        AssertRefused(app, DomainErrors.NoDocuments, () => app.Resubmit(1, Later));
    }

    // TC-32
    [Fact]
    public void Resubmit_by_another_user_is_refused()
    {
        var app = InStatus(ApplicationStatus.NeedsInfo);

        AssertRefused(app, DomainErrors.NotApplicant, () => app.Resubmit(2, Later));

        // Still the actor error when the data is wrong too.
        app.RemoveDocument(1, app.Documents[0].Id, Now);
        AssertRefused(app, DomainErrors.NotApplicant, () => app.Resubmit(2, Later));
    }

    // TC-33
    [Theory]
    [InlineData(ApplicationStatus.Approved)]
    [InlineData(ApplicationStatus.Rejected)]
    public void Closed_application_refuses_every_change(ApplicationStatus status)
    {
        var app = InStatus(status);

        // The wrong actor and bad data prove that "closed" is checked first.
        Action[] actions =
        [
            () => app.UpdateDraft(2, "", "{}", Later),
            () => app.AddDocument(2, "a.pdf", "b.pdf", "application/pdf", 1, Later),
            () => app.RemoveDocument(2, 999, Later),
            () => app.Submit(2, Step1, Later),
            () => app.Claim(1, UserRole.Student, Step2, Later),
            () => app.Approve(2, WorkflowSteps, Later),
            () => app.Reject(2, "", Later),
            () => app.RequestInfo(2, "", Later),
            () => app.Resubmit(2, Later)
        ];

        foreach (var action in actions)
        {
            AssertRefused(app, DomainErrors.ApplicationClosed, action);
        }

        Assert.Single(app.Documents);
    }

    [Fact]
    public void Review_records_the_decision_for_the_current_round()
    {
        var app = InStatus(ApplicationStatus.NeedsInfo);
        app.Resubmit(1, Now);
        ForceId(app, 42);

        var review = Review.Record(app, Step1.Id, LecturerId, ReviewDecision.NeedsInfo, "  Bổ sung CV  ", Later);

        Assert.Same(app, review.Application);
        Assert.Equal(42, review.ApplicationId);
        Assert.Equal(Step1.Id, review.StepId);
        Assert.Equal(2, review.Round);
        Assert.Equal(LecturerId, review.ReviewerId);
        Assert.Equal(ReviewDecision.NeedsInfo, review.Decision);
        Assert.Equal("Bổ sung CV", review.Comment);
        Assert.Equal(Later, review.CreatedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Review_stores_a_blank_comment_as_null(string? comment)
    {
        var app = InStatus(ApplicationStatus.InReview);

        var review = Review.Record(app, Step1.Id, LecturerId, ReviewDecision.Approved, comment, Later);

        Assert.Null(review.Comment);
    }

    [Fact]
    public void Review_cuts_a_long_comment_without_splitting_a_surrogate_pair()
    {
        var app = InStatus(ApplicationStatus.InReview);

        var plain = Review.Record(
            app, Step1.Id, LecturerId, ReviewDecision.Approved, new string('a', 2001), Later);
        var surrogate = Review.Record(
            app, Step1.Id, LecturerId, ReviewDecision.Approved, new string('a', 1999) + "\U0001F600", Later);

        Assert.Equal(new string('a', 2000), plain.Comment);
        Assert.Equal(new string('a', 1999), surrogate.Comment);
    }

    private static void AssertRefused(Application app, string code, Action action)
    {
        var before = (app.Status, app.AssigneeId, app.CurrentStepId, app.Round, app.UpdatedAt);

        var error = Assert.Throws<DomainException>(action);

        Assert.Equal(code, error.Code);
        Assert.Equal(before, (app.Status, app.AssigneeId, app.CurrentStepId, app.Round, app.UpdatedAt));
    }
}
