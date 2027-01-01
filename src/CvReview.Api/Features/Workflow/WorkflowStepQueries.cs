using CvReview.Api.Data;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Workflow;

public static class WorkflowStepQueries
{
    public static async Task<WorkflowStep> GetCurrentStepAsync(
        this AppDbContext db,
        Application app,
        CancellationToken ct)
    {
        var step = app.CurrentStepId is { } stepId
            ? await db.WorkflowSteps.SingleOrDefaultAsync(s => s.Id == stepId, ct)
            : null;

        return step
            ?? throw new DomainException(DomainErrors.InvalidTransition, "Application is not at a workflow step.");
    }

    public static Task<List<WorkflowStep>> GetWorkflowStepsAsync(
        this AppDbContext db,
        Application app,
        CancellationToken ct) =>
        db.WorkflowSteps
            .AsNoTracking()
            .Where(s => s.ApplicationTypeId == app.ApplicationTypeId)
            .OrderBy(s => s.StepOrder)
            .ToListAsync(ct);
}
