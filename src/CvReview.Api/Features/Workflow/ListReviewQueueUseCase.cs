using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Api.Features.Applications;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Workflow;

public sealed class ListReviewQueueUseCase(AppDbContext db, ICurrentUser currentUser) : IUseCase
{
    public async Task<PagedResult<ApplicationSummaryDto>> ExecuteAsync(
        string? status,
        bool? assignedToMe,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        var (pageNumber, size) = Paging.Validate(page, pageSize);
        var statusFilter = EnumQuery.Parse<ApplicationStatus>(status, "status");
        if (statusFilter is { } requested && requested is not (ApplicationStatus.Submitted or ApplicationStatus.InReview))
        {
            throw new ApiException(
                StatusCodes.Status400BadRequest,
                ApiErrorCodes.ValidationFailed,
                "status must be Submitted or InReview.");
        }

        // Read outside the query: inside it, EF would wrap the 401 ApiException of an unreadable token into a 500.
        var userId = currentUser.Id;
        var role = currentUser.Role;

        // The step decides who waits: only applications at a step that needs this role, and not the user's own.
        var pending = db.Applications.AsNoTracking()
            .VisibleTo(currentUser)
            .Join(db.WorkflowSteps.AsNoTracking(), a => a.CurrentStepId, s => (int?)s.Id, (a, s) => new { a, s })
            .Where(x => x.s.RequiredRole == role
                && x.a.ApplicantId != userId
                && (x.a.Status == ApplicationStatus.Submitted || x.a.Status == ApplicationStatus.InReview));

        if (statusFilter is { } wanted)
        {
            pending = pending.Where(x => x.a.Status == wanted);
        }

        if (assignedToMe == true)
        {
            pending = pending.Where(x => x.a.AssigneeId == userId);
        }

        var total = await pending.CountAsync(ct);

        // Past the last row: answer without a query, and without an int overflow in the Skip.
        var skip = (long)(pageNumber - 1) * size;
        if (skip >= total)
        {
            return new PagedResult<ApplicationSummaryDto>(Array.Empty<ApplicationSummaryDto>(), pageNumber, size, total);
        }

        // Longest wait first: the oldest UpdatedAt, then a stable Id.
        var rows = await pending
            .OrderBy(x => x.a.UpdatedAt)
            .ThenBy(x => x.a.Id)
            .Skip((int)skip)
            .Take(size)
            .Select(x => new QueueRow(
                x.a.Id,
                x.a.Title,
                x.a.Status,
                x.s.StepOrder,
                x.a.AssigneeId,
                x.a.Round,
                x.a.UpdatedAt,
                x.a.SubmittedAt))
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
    private sealed record QueueRow(
        long Id,
        string Title,
        ApplicationStatus Status,
        int CurrentStepOrder,
        long? AssigneeId,
        int Round,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? SubmittedAt);
}
