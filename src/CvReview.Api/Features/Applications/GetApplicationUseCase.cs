using System.Text.Json;
using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Applications;

public sealed class GetApplicationUseCase(AppDbContext db, ICurrentUser currentUser) : IUseCase
{
    public async Task<ApplicationDetailDto> ExecuteAsync(long id, CancellationToken ct)
    {
        // Hidden and missing look the same to the caller (BE-2).
        var app = await db.Applications.AsNoTracking()
            .VisibleTo(currentUser)
            .Include(a => a.Documents)
            .SingleOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new ApiException(StatusCodes.Status404NotFound, ApiErrorCodes.NotFound, "Application not found.");

        var typeCode = await db.ApplicationTypes.AsNoTracking()
            .Where(t => t.Id == app.ApplicationTypeId)
            .Select(t => t.Code)
            .SingleAsync(ct);

        int? stepOrder = null;
        string? stepName = null;
        if (app.CurrentStepId is { } stepId)
        {
            var step = await db.WorkflowSteps.AsNoTracking()
                .Where(s => s.Id == stepId)
                .Select(s => new { s.StepOrder, s.Name })
                .SingleAsync(ct);
            stepOrder = step.StepOrder;
            stepName = step.Name;
        }

        // Clone before the document is disposed: the element must outlive the parse.
        using var formDocument = JsonDocument.Parse(app.FormData);
        var formData = formDocument.RootElement.Clone();

        var documents = app.Documents
            .OrderBy(d => d.UploadedAt)
            .ThenBy(d => d.Id)
            .Select(DocumentDto.From)
            .ToList();

        return new ApplicationDetailDto(
            app.Id,
            typeCode,
            app.ApplicantId,
            app.Title,
            formData,
            app.Status.ToString(),
            stepOrder,
            stepName,
            app.AssigneeId,
            app.Round,
            app.Version,
            app.CreatedAt,
            app.UpdatedAt,
            app.SubmittedAt,
            documents);
    }
}
