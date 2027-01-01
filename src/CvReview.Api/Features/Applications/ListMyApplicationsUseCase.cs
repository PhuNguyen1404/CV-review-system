using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Applications;

public sealed class ListMyApplicationsUseCase(AppDbContext db, ICurrentUser currentUser) : IUseCase
{
    public async Task<PagedResult<ApplicationSummaryDto>> ExecuteAsync(
        string? status,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        var (pageNumber, size) = Paging.Validate(page, pageSize);
        var statusFilter = EnumQuery.Parse<ApplicationStatus>(status, "status");

        // Read outside the query: inside it, EF would wrap the 401 ApiException of an unreadable token into a 500.
        var userId = currentUser.Id;
        var query = db.Applications.AsNoTracking().Where(a => a.ApplicantId == userId);
        if (statusFilter is { } wanted)
        {
            query = query.Where(a => a.Status == wanted);
        }

        var total = await query.CountAsync(ct);

        // Past the last row: answer without a query, and without an int overflow in the Skip.
        var skip = (long)(pageNumber - 1) * size;
        if (skip >= total)
        {
            return new PagedResult<ApplicationSummaryDto>(Array.Empty<ApplicationSummaryDto>(), pageNumber, size, total);
        }

        var rows = await query
            .OrderByDescending(a => a.UpdatedAt)
            .ThenByDescending(a => a.Id)
            .Skip((int)skip)
            .Take(size)
            .Select(a => new ApplicationRow(
                a.Id,
                a.Title,
                a.Status,
                db.WorkflowSteps
                    .Where(s => s.Id == a.CurrentStepId)
                    .Select(s => (int?)s.StepOrder)
                    .FirstOrDefault(),
                a.AssigneeId,
                a.Round,
                a.UpdatedAt,
                a.SubmittedAt))
            .ToListAsync(ct);

        var items = rows
            .Select(r => new ApplicationSummaryDto(
                r.Id,
                r.Title,
                r.Status.ToString(),
                r.CurrentStepOrder,
                r.AssigneeId,
                r.Round,
                r.UpdatedAt,
                r.SubmittedAt))
            .ToList();

        return new PagedResult<ApplicationSummaryDto>(items, pageNumber, size, total);
    }

    // The enum is kept as a value here; ToString() runs in memory, never in the SQL.
    private sealed record ApplicationRow(
        long Id,
        string Title,
        ApplicationStatus Status,
        int? CurrentStepOrder,
        long? AssigneeId,
        int Round,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? SubmittedAt);
}
