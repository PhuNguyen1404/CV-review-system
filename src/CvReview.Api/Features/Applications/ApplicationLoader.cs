using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Applications;

public sealed class ApplicationLoader(AppDbContext db, ICurrentUser currentUser) : IUseCase
{
    public async Task<Application> GetForChangeAsync(
        long id,
        uint? expectedRowVersion,
        bool includeDocuments,
        CancellationToken ct)
    {
        var query = db.Applications.VisibleTo(currentUser);
        if (includeDocuments)
        {
            query = query.Include(a => a.Documents);
        }

        var application = await query.SingleOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new ApiException(StatusCodes.Status404NotFound, ApiErrorCodes.NotFound, "Application not found.");

        if (expectedRowVersion is { } version)
        {
            // The UPDATE then matches only the version the client has seen.
            db.Entry(application).Property(a => a.Version).OriginalValue = version;
        }

        return application;
    }

    public async Task<ApplicationStateDto> ToStateAsync(Application app, CancellationToken ct)
    {
        int? stepOrder = null;
        if (app.CurrentStepId is { } stepId)
        {
            stepOrder = await db.WorkflowSteps
                .Where(s => s.Id == stepId)
                .Select(s => s.StepOrder)
                .SingleAsync(ct);
        }

        return new ApplicationStateDto(
            app.Id, app.Status.ToString(), stepOrder, app.AssigneeId, app.Round, app.Version);
    }
}
