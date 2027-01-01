using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Applications;

public sealed class CreateApplicationUseCase(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ApplicationLoader loader) : IUseCase
{
    public async Task<ApplicationStateDto> ExecuteAsync(CreateApplicationRequest r, CancellationToken ct)
    {
        var typeCode = r.TypeCode?.Trim().ToUpperInvariant();
        var type = await db.ApplicationTypes.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Code == typeCode, ct)
            ?? throw new ApiException(
                StatusCodes.Status422UnprocessableEntity,
                ApiErrorCodes.UnknownApplicationType,
                "Unknown application type.");

        var now = timeProvider.GetUtcNow();
        var app = Application.Create(
            currentUser.Id, type.Id, r.Title ?? "", FormDataInput.ToJsonText(r.FormData), now);
        db.Applications.Add(app);
        db.AuditLogs.Add(AuditLog.Record(app, currentUser.Id, AuditActions.Created, null, now));
        await db.SaveChangesAsync(ct);

        return await loader.ToStateAsync(app, ct);
    }
}
