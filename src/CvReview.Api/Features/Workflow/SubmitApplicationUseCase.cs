using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Features.Applications;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Workflow;

public sealed class SubmitApplicationUseCase(
    AppDbContext db,
    ApplicationLoader loader,
    ICurrentUser currentUser,
    TimeProvider clock,
    TransitionRecorder recorder) : IUseCase
{
    public async Task<ApplicationStateDto> ExecuteAsync(long id, RowVersionRequest r, CancellationToken ct)
    {
        var application = await loader.GetForChangeAsync(id, r.RowVersion, includeDocuments: true, ct);

        var firstStep = await db.WorkflowSteps
            .Where(s => s.ApplicationTypeId == application.ApplicationTypeId)
            .OrderBy(s => s.StepOrder)
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException(
                $"No workflow steps configured for application type {application.ApplicationTypeId}.");

        var from = application.Status;
        var now = clock.GetUtcNow();
        application.Submit(currentUser.Id, firstStep, now);
        recorder.Record(application, from, currentUser.Id, AuditActions.Submitted, now);
        await db.SaveChangesAsync(ct);

        return await loader.ToStateAsync(application, ct);
    }
}
