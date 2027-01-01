using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Features.Applications;
using CvReview.Domain;

namespace CvReview.Api.Features.Workflow;

public sealed class RequestInfoUseCase(
    AppDbContext db,
    ApplicationLoader loader,
    ICurrentUser currentUser,
    TimeProvider clock,
    TransitionRecorder recorder) : IUseCase
{
    public async Task<ApplicationStateDto> ExecuteAsync(long id, ReasonRequest r, CancellationToken ct)
    {
        var application = await loader.GetForChangeAsync(id, r.RowVersion, includeDocuments: false, ct);
        var current = await db.GetCurrentStepAsync(application, ct);

        var from = application.Status;
        var now = clock.GetUtcNow();
        application.RequestInfo(currentUser.Id, r.Reason, now);
        var review = Review.Record(
            application, current.Id, currentUser.Id, ReviewDecision.NeedsInfo, r.Reason, now);
        recorder.Record(
            application, from, currentUser.Id, AuditActions.InfoRequested, now, review.Comment, review);
        await db.SaveChangesAsync(ct);

        return await loader.ToStateAsync(application, ct);
    }
}
