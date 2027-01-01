using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Features.Applications;
using CvReview.Domain;

namespace CvReview.Api.Features.Workflow;

public sealed class ApproveApplicationUseCase(
    AppDbContext db,
    ApplicationLoader loader,
    ICurrentUser currentUser,
    TimeProvider clock,
    TransitionRecorder recorder) : IUseCase
{
    public async Task<ApplicationStateDto> ExecuteAsync(long id, ApproveRequest r, CancellationToken ct)
    {
        var application = await loader.GetForChangeAsync(id, r.RowVersion, includeDocuments: false, ct);

        // The domain chooses the next step from the complete ordered workflow.
        var current = await db.GetCurrentStepAsync(application, ct);
        var workflowSteps = await db.GetWorkflowStepsAsync(application, ct);

        var from = application.Status;
        var now = clock.GetUtcNow();
        application.Approve(currentUser.Id, workflowSteps, now);

        // Review.Record would silently cut a longer comment. Checked after the domain call, so a closed
        // application or another reviewer is refused first (409/403 before 422); nothing is saved on the throw.
        if (r.Comment?.Trim().Length > Application.MaxReasonLength)
        {
            throw new DomainException(
                DomainErrors.InvalidInput,
                $"The comment can be at most {Application.MaxReasonLength} characters.");
        }

        var review = Review.Record(
            application, current.Id, currentUser.Id, ReviewDecision.Approved, r.Comment, now);
        recorder.Record(application, from, currentUser.Id, AuditActions.Approved, now, review.Comment, review);
        await db.SaveChangesAsync(ct);

        return await loader.ToStateAsync(application, ct);
    }
}
