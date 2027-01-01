namespace CvReview.Domain.Tests;

internal static class DomainTestData
{
    public static readonly DateTimeOffset Now = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);

    // Used for the action under test, so that an unwanted UpdatedAt change is visible.
    public static readonly DateTimeOffset Later = Now.AddHours(1);

    public static readonly WorkflowStep Step1 = new(1, 1, 1, "Giảng viên duyệt", UserRole.Lecturer);
    public static readonly WorkflowStep Step2 = new(2, 1, 2, "Trưởng khoa duyệt", UserRole.Dean);
    public static readonly WorkflowStep[] WorkflowSteps = [Step1, Step2];

    public static Application NewDraft(long applicantId = 1) =>
        Application.Create(applicantId, 1, "Học bổng A", "{}", Now);

    public static Application WithDocument(Application app)
    {
        app.AddDocument(app.ApplicantId, "bang-diem.pdf", "stored.pdf", "application/pdf", 100, Now);
        return app;
    }

    public const long LecturerId = 100;
    public const long DeanId = 200;

    /// <summary>
    /// An application of user 1 with one document, brought to <paramref name="status"/> by the domain methods.
    /// <paramref name="atStep"/> 2 applies to Submitted, InReview, NeedsInfo and Rejected.
    /// </summary>
    public static Application InStatus(ApplicationStatus status, int atStep = 1)
    {
        var app = WithDocument(NewDraft());
        if (status == ApplicationStatus.Draft)
        {
            return app;
        }

        app.Submit(app.ApplicantId, Step1, Now);
        if (status == ApplicationStatus.Approved || atStep == 2)
        {
            app.Claim(LecturerId, UserRole.Lecturer, Step1, Now);
            app.Approve(LecturerId, WorkflowSteps, Now);
        }

        if (status == ApplicationStatus.Submitted)
        {
            return app;
        }

        var step = app.CurrentStepId == Step2.Id ? Step2 : Step1;
        var reviewerId = step == Step2 ? DeanId : LecturerId;
        app.Claim(reviewerId, step.RequiredRole, step, Now);

        switch (status)
        {
            case ApplicationStatus.InReview:
                break;
            case ApplicationStatus.Approved:
                app.Approve(reviewerId, WorkflowSteps, Now);
                break;
            case ApplicationStatus.Rejected:
                app.Reject(reviewerId, "Không đạt", Now);
                break;
            case ApplicationStatus.NeedsInfo:
                app.RequestInfo(reviewerId, "Bổ sung hồ sơ", Now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, null);
        }

        return app;
    }

    // Document ids come from the database; tests need a distinct non-default one.
    public static void ForceId(Document document, long id) =>
        typeof(Document).GetProperty(nameof(Document.Id))!.SetValue(document, id);

    public static void ForceId(Application app, long id) =>
        typeof(Application).GetProperty(nameof(Application.Id))!.SetValue(app, id);
}
