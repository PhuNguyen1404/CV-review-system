using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Features.Applications;
using CvReview.Domain;

namespace CvReview.Api.Features.Workflow;

public sealed class ResubmitApplicationUseCase(
    AppDbContext db,
    ApplicationLoader loader,
    ICurrentUser currentUser,
    TimeProvider clock,
    TransitionRecorder recorder) : IUseCase
{
    public async Task<ApplicationStateDto> ExecuteAsync(long id, RowVersionRequest r, CancellationToken ct)
    {
        var application = await loader.GetForChangeAsync(id, r.RowVersion, includeDocuments: true, ct);

        var from = application.Status;
        var now = clock.GetUtcNow();
        application.Resubmit(currentUser.Id, now);
        recorder.Record(application, from, currentUser.Id, AuditActions.Resubmitted, now);
        await db.SaveChangesAsync(ct);

        return await loader.ToStateAsync(application, ct);
    }
}
