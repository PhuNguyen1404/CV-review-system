using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Data;

public sealed class AuditLogAppendOnlyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<long> CreateAuditLogAsync()
    {
        long id = 0;
        await factory.WithDbAsync(async db =>
        {
            var student = await db.Users.SingleAsync(u => u.Email == SeedUsers.Student1);
            var now = factory.Clock.GetUtcNow();
            var application = Application.Create(student.Id, 1, "Hồ sơ test", "{}", now);
            var log = AuditLog.Record(application, student.Id, AuditActions.Created, null, now);
            db.AuditLogs.Add(log);
            await db.SaveChangesAsync();
            id = log.Id;
        });
        return id;
    }

    private async Task AssertUnchangedAsync(long id) =>
        await factory.WithDbAsync(async db =>
        {
            var log = await db.AuditLogs.SingleAsync(a => a.Id == id);
            Assert.Null(log.Detail);
        });

    [Fact]
    public async Task ModifiedAuditLog_IsRejected()
    {
        var id = await CreateAuditLogAsync();

        await factory.WithDbAsync(async db =>
        {
            var log = await db.AuditLogs.SingleAsync(a => a.Id == id);
            db.Entry(log).State = EntityState.Modified;

            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        });
        await factory.WithDbAsync(async db =>
        {
            var log = await db.AuditLogs.SingleAsync(a => a.Id == id);
            db.Entry(log).Property(a => a.Detail).CurrentValue = "tampered";

            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        });

        await AssertUnchangedAsync(id);
    }

    [Fact]
    public async Task DeletedAuditLog_IsRejected()
    {
        var id = await CreateAuditLogAsync();

        await factory.WithDbAsync(async db =>
        {
            db.AuditLogs.Remove(await db.AuditLogs.SingleAsync(a => a.Id == id));

            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        });

        await AssertUnchangedAsync(id);
    }
}
