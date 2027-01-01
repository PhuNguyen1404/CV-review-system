using static CvReview.Domain.Tests.DomainTestData;

namespace CvReview.Domain.Tests;

// TC-34: every (status, action) pair that is not in the transition table is refused.
public sealed class TransitionMatrixTests
{
    private static readonly (ApplicationStatus Status, string Action)[] AllowedPairs =
    [
        (ApplicationStatus.Draft, nameof(Application.UpdateDraft)),
        (ApplicationStatus.Draft, nameof(Application.AddDocument)),
        (ApplicationStatus.Draft, nameof(Application.RemoveDocument)),
        (ApplicationStatus.Draft, nameof(Application.Submit)),
        (ApplicationStatus.Submitted, nameof(Application.Claim)),
        (ApplicationStatus.InReview, nameof(Application.Approve)),
        (ApplicationStatus.InReview, nameof(Application.Reject)),
        (ApplicationStatus.InReview, nameof(Application.RequestInfo)),
        (ApplicationStatus.NeedsInfo, nameof(Application.UpdateDraft)),
        (ApplicationStatus.NeedsInfo, nameof(Application.AddDocument)),
        (ApplicationStatus.NeedsInfo, nameof(Application.RemoveDocument)),
        (ApplicationStatus.NeedsInfo, nameof(Application.Resubmit))
    ];

    private static readonly string[] Actions =
    [
        nameof(Application.UpdateDraft),
        nameof(Application.AddDocument),
        nameof(Application.RemoveDocument),
        nameof(Application.Submit),
        nameof(Application.Claim),
        nameof(Application.Approve),
        nameof(Application.Reject),
        nameof(Application.RequestInfo),
        nameof(Application.Resubmit)
    ];

    public static TheoryData<ApplicationStatus, string> ForbiddenPairs()
    {
        var pairs = new TheoryData<ApplicationStatus, string>();
        foreach (var status in Enum.GetValues<ApplicationStatus>())
        {
            foreach (var action in Actions.Where(a => !AllowedPairs.Contains((status, a))))
            {
                pairs.Add(status, action);
            }
        }

        return pairs;
    }

    [Fact]
    public void Matrix_has_42_forbidden_pairs()
    {
        Assert.Equal(42, ForbiddenPairs().Count);
    }

    [Theory]
    [MemberData(nameof(ForbiddenPairs))]
    public void Action_outside_the_table_is_refused(ApplicationStatus status, string action)
    {
        var app = InStatus(status);
        var document = app.Documents[0];
        var before = (app.Status, app.AssigneeId, app.CurrentStepId, app.Round, app.UpdatedAt, app.Title);

        var error = Assert.Throws<DomainException>(() => Perform(app, action));

        var closed = status is ApplicationStatus.Approved or ApplicationStatus.Rejected;
        Assert.Equal(closed ? DomainErrors.ApplicationClosed : DomainErrors.InvalidTransition, error.Code);
        Assert.Equal(
            before,
            (app.Status, app.AssigneeId, app.CurrentStepId, app.Round, app.UpdatedAt, app.Title));
        Assert.Same(document, Assert.Single(app.Documents));
    }

    // Each action is performed by the right person with valid data, so only the transition can be wrong.
    private static void Perform(Application app, string action)
    {
        var applicant = app.ApplicantId;
        var reviewer = app.AssigneeId ?? LecturerId;
        switch (action)
        {
            case nameof(Application.UpdateDraft):
                app.UpdateDraft(applicant, "Mới", "{}", Later);
                break;
            case nameof(Application.AddDocument):
                app.AddDocument(applicant, "a.pdf", "b.pdf", "application/pdf", 1, Later);
                break;
            case nameof(Application.RemoveDocument):
                app.RemoveDocument(applicant, app.Documents[0].Id, Later);
                break;
            case nameof(Application.Submit):
                app.Submit(applicant, Step1, Later);
                break;
            case nameof(Application.Claim):
                app.Claim(LecturerId, UserRole.Lecturer, Step1, Later);
                break;
            case nameof(Application.Approve):
                app.Approve(reviewer, WorkflowSteps, Later);
                break;
            case nameof(Application.Reject):
                app.Reject(reviewer, "Lý do", Later);
                break;
            case nameof(Application.RequestInfo):
                app.RequestInfo(reviewer, "Lý do", Later);
                break;
            case nameof(Application.Resubmit):
                app.Resubmit(applicant, Later);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, null);
        }
    }
}
