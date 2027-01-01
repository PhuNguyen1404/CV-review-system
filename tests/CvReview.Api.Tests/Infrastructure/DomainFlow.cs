using CvReview.Api.Data;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Infrastructure;

/// <summary>
/// Moves an application through the domain, straight in the database, without the workflow endpoints.
/// Each move records its audit row with the same instant, as the use cases do.
/// </summary>
public static class DomainFlow
{
    public static Task ClaimAsync(ApiFactory f, long id, string email) =>
        ActAsync(f, id, email, AuditActions.Claimed, async (db, app, actor, now) =>
        {
            var step = await db.WorkflowSteps.SingleAsync(s => s.Id == app.CurrentStepId);
            app.Claim(actor.Id, actor.Role, step, now);
        });

    public static Task ApproveAsync(ApiFactory f, long id, string email) =>
        ActAsync(f, id, email, AuditActions.Approved, async (db, app, actor, now) =>
        {
            var steps = await db.WorkflowSteps
                .Where(s => s.ApplicationTypeId == app.ApplicationTypeId)
                .OrderBy(s => s.StepOrder)
                .ToListAsync();
            app.Approve(actor.Id, steps, now);
        });

    public static Task RequestInfoAsync(ApiFactory f, long id, string email, string reason) =>
        ActAsync(f, id, email, AuditActions.InfoRequested, (_, app, actor, now) =>
        {
            app.RequestInfo(actor.Id, reason, now);
            return Task.CompletedTask;
        });

    public static Task ResubmitAsync(ApiFactory f, long id, string email) =>
        ActAsync(f, id, email, AuditActions.Resubmitted, (_, app, actor, now) =>
        {
            app.Resubmit(actor.Id, now);
            return Task.CompletedTask;
        });

    private static async Task ActAsync(
        ApiFactory f,
        long id,
        string actorEmail,
        string action,
        Func<AppDbContext, Application, User, DateTimeOffset, Task> change)
    {
        await f.WithDbAsync(async db =>
        {
            var app = await db.Applications.Include(a => a.Documents).SingleAsync(a => a.Id == id);
            var actor = await db.Users.SingleAsync(u => u.Email == actorEmail);
            var now = f.Clock.GetUtcNow();
            var from = app.Status;
            await change(db, app, actor, now);
            db.AuditLogs.Add(AuditLog.Record(app, actor.Id, action, from, now));
            await db.SaveChangesAsync();
        });
    }
}
