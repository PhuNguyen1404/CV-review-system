using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CvReview.Api.Tests.Data;

// TC-79
public sealed class ReviewUniquenessTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task SecondReview_ForSameStepAndRound_IsRejectedByTheDatabase()
    {
        await factory.WithDbAsync(async db =>
        {
            var student = await db.Users.SingleAsync(u => u.Email == SeedUsers.Student1);
            var lecturer = await db.Users.SingleAsync(u => u.Email == SeedUsers.Lecturer1);
            var step = await db.WorkflowSteps.SingleAsync(s => s.Id == 1);
            var now = factory.Clock.GetUtcNow();
            var application = Application.Create(student.Id, 1, "Hồ sơ test", "{}", now);
            application.AddDocument(
                student.Id, "bang-diem.pdf", $"{Guid.NewGuid():N}.pdf", "application/pdf", 100, now);
            application.Submit(student.Id, step, now);
            db.Applications.Add(application);
            await db.SaveChangesAsync();

            db.Reviews.Add(Review.Record(application, 1, lecturer.Id, ReviewDecision.Approved, null, now));
            await db.SaveChangesAsync();

            db.Reviews.Add(Review.Record(application, 1, lecturer.Id, ReviewDecision.Approved, null, now));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

            Assert.Equal("23505", ((PostgresException)error.InnerException!).SqlState);
        });
    }
}
