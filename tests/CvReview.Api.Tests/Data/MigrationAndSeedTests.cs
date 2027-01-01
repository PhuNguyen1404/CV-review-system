using CvReview.Api.Data;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Data;

public sealed class MigrationAndSeedTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task MigrationAndSeed_CreateReferenceDataAndUsersOnce()
    {
        // The fixture has already migrated and seeded an empty database; this is the second run.
        await factory.WithDbAsync(db => DevDataSeeder.SeedAsync(
            db, new PasswordHasher<User>(), SeedUsers.Password, factory.Clock, CancellationToken.None));

        await factory.WithDbAsync(async db =>
        {
            var type = Assert.Single(await db.ApplicationTypes.ToListAsync());
            Assert.Equal("SCHOLARSHIP", type.Code);

            var steps = await db.WorkflowSteps.OrderBy(s => s.StepOrder).ToListAsync();
            Assert.Equal(
                [(type.Id, 1, UserRole.Lecturer), (type.Id, 2, UserRole.Dean)],
                steps.Select(s => (s.ApplicationTypeId, s.StepOrder, s.RequiredRole)));

            var users = await db.Users.OrderBy(u => u.Email).ToListAsync();
            Assert.Equal(
                [
                    (SeedUsers.Dean1, UserRole.Dean),
                    (SeedUsers.Lecturer1, UserRole.Lecturer),
                    (SeedUsers.Lecturer2, UserRole.Lecturer),
                    (SeedUsers.Student1, UserRole.Student),
                    (SeedUsers.Student2, UserRole.Student),
                ],
                users.Select(u => (u.Email, u.Role)));
        });
    }
}
