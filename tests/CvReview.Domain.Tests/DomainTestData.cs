namespace CvReview.Domain.Tests;

internal static class DomainTestData
{
    public static readonly DateTimeOffset Now = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);

    // Used for the action under test, so that an unwanted UpdatedAt change is visible.
    public static readonly DateTimeOffset Later = Now.AddHours(1);

    public static readonly WorkflowStep Step1 = new(1, 1, 1, "Giảng viên duyệt", UserRole.Lecturer);
    public static readonly WorkflowStep Step2 = new(2, 1, 2, "Trưởng khoa duyệt", UserRole.Dean);

    public static Application NewDraft(long applicantId = 1) =>
        Application.Create(applicantId, 1, "Học bổng A", "{}", Now);

    public static Application WithDocument(Application app)
    {
        app.AddDocument(app.ApplicantId, "bang-diem.pdf", "stored.pdf", "application/pdf", 100, Now);
        return app;
    }

    // Group 1 has no domain method leading to InReview, NeedsInfo, Approved or Rejected,
    // so the status is set by reflection. task-007 will replace this with the real methods.
    public static void ForceStatus(Application app, ApplicationStatus status) =>
        typeof(Application).GetProperty(nameof(Application.Status))!.SetValue(app, status);

    // Document ids come from the database; tests need a distinct non-default one.
    public static void ForceId(Document document, long id) =>
        typeof(Document).GetProperty(nameof(Document.Id))!.SetValue(document, id);

    public static void ForceId(Application app, long id) =>
        typeof(Application).GetProperty(nameof(Application.Id))!.SetValue(app, id);
}
