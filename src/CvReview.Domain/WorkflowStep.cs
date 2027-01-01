namespace CvReview.Domain;

public sealed class WorkflowStep
{
    public int Id { get; private set; }
    public int ApplicationTypeId { get; private set; }
    public int StepOrder { get; private set; }
    public string Name { get; private set; } = null!;
    public UserRole RequiredRole { get; private set; }

    // For EF Core materialization.
    private WorkflowStep()
    {
    }

    public WorkflowStep(int id, int applicationTypeId, int stepOrder, string name, UserRole requiredRole)
    {
        Id = id;
        ApplicationTypeId = applicationTypeId;
        StepOrder = stepOrder;
        Name = name;
        RequiredRole = requiredRole;
    }
}
