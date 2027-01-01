using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Features.Applications;
using CvReview.Domain;

namespace CvReview.Api.Features.Workflow;

public sealed class ClaimApplicationUseCase(
    AppDbContext db,
    ApplicationLoader loader,
    ICurrentUser currentUser,
    TimeProvider clock,
    TransitionRecorder recorder) : IUseCase
{
    public async Task<ApplicationStateDto> ExecuteAsync(long id, RowVersionRequest r, CancellationToken ct)
    {
        var application = await loader.GetForChangeAsync(id, r.RowVersion, includeDocuments: false, ct);
        var step = await db.GetCurrentStepAsync(application, ct);

        var from = application.Status;
        var now = clock.GetUtcNow();
        application.Claim(currentUser.Id, currentUser.Role, step, now);
        recorder.Record(application, from, currentUser.Id, AuditActions.Claimed, now);
        await db.SaveChangesAsync(ct);

        return await loader.ToStateAsync(application, ct);
    }
}
