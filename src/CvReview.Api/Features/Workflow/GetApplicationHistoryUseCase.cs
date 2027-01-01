using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Api.Features.Applications;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Workflow;

public sealed class GetApplicationHistoryUseCase(AppDbContext db, ICurrentUser currentUser) : IUseCase
{
    // C-18: a bounded history, even though one application rarely has more than a few dozen entries.
    private const int MaxEntries = 500;

    public async Task<IReadOnlyList<AuditEntryDto>> ExecuteAsync(long id, CancellationToken ct)
    {
        // Hidden and missing look the same to the caller (BE-2); the history is read through its application.
        var visible = await db.Applications.AsNoTracking()
            .VisibleTo(currentUser)
            .AnyAsync(a => a.Id == id, ct);
        if (!visible)
        {
            throw new ApiException(StatusCodes.Status404NotFound, ApiErrorCodes.NotFound, "Application not found.");
        }

        var rows = await db.AuditLogs.AsNoTracking()
            .Where(l => l.ApplicationId == id)
            .OrderBy(l => l.CreatedAt)
            .ThenBy(l => l.Id)
            .Take(MaxEntries)
            .Select(l => new AuditRow(
                l.Id,
                l.Action,
                l.FromStatus,
                l.ToStatus,
                l.ActorId,
                l.Detail,
                l.CreatedAt))
            .ToListAsync(ct);

        return rows
            .Select(r => new AuditEntryDto(
                r.Id,
                r.Action,
                r.FromStatus?.ToString(),
                r.ToStatus.ToString(),
                r.ActorId,
                r.Detail,
                r.CreatedAt))
            .ToList();
    }

    // The enums are kept as values here; ToString() runs in memory, never in the SQL.
    private sealed record AuditRow(
        long Id,
        string Action,
        ApplicationStatus? FromStatus,
        ApplicationStatus ToStatus,
        long ActorId,
        string? Detail,
        DateTimeOffset CreatedAt);
}
