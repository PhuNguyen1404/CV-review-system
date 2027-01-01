namespace CvReview.Domain;

public static class DomainErrors
{
    public const string InvalidTransition = "invalid_transition";
    public const string ApplicationClosed = "application_closed";
    public const string NotApplicant = "not_applicant";
    public const string NotAssignee = "not_assignee";
    public const string WrongRole = "wrong_role";
    public const string OwnApplication = "own_application";
    public const string ReasonRequired = "reason_required";
    public const string NoDocuments = "no_documents";
    public const string TooManyDocuments = "too_many_documents";
    public const string DocumentNotFound = "document_not_found";
    public const string InvalidInput = "invalid_input";
}
