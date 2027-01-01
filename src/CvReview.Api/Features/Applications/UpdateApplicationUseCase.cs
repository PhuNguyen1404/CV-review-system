using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Domain;

namespace CvReview.Api.Features.Applications;

public sealed class UpdateApplicationUseCase(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ApplicationLoader loader) : IUseCase
{
    public async Task<ApplicationStateDto> ExecuteAsync(long id, UpdateApplicationRequest r, CancellationToken ct)
    {
        var app = await loader.GetForChangeAsync(id, r.RowVersion, includeDocuments: false, ct);
        app.UpdateDraft(
            currentUser.Id, r.Title ?? "", FormDataInput.ToJsonText(r.FormData), timeProvider.GetUtcNow());
        await db.SaveChangesAsync(ct);

        return await loader.ToStateAsync(app, ct);
    }
}
