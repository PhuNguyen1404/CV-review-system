using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Data;

public sealed class UserAuthStatePersistenceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task NewUser_DeactivatedBeforeFirstSave_IsStoredAsInactive()
    {
        var email = $"inactive-{Guid.NewGuid():N}@example.edu";
        await factory.WithDbAsync(async db =>
        {
            var user = new User(email, "Inactive User", "hash", UserRole.Student, factory.Clock.GetUtcNow());
            user.Deactivate();
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });

        // A fresh context, so the values come from the database and not from the tracked entity.
        await factory.WithDbAsync(async db =>
        {
            var stored = await db.Users.AsNoTracking().SingleAsync(u => u.Email == email);

            Assert.False(stored.IsActive);
            Assert.Equal(1, stored.AuthVersion);
        });
    }

    [Fact]
    public async Task NewUser_LeftActive_IsStoredAsActive()
    {
        var email = $"active-{Guid.NewGuid():N}@example.edu";
        await factory.WithDbAsync(async db =>
        {
            db.Users.Add(new User(email, "Active User", "hash", UserRole.Student, factory.Clock.GetUtcNow()));
            await db.SaveChangesAsync();
        });

        await factory.WithDbAsync(async db =>
        {
            var stored = await db.Users.AsNoTracking().SingleAsync(u => u.Email == email);

            Assert.True(stored.IsActive);
            Assert.Equal(0, stored.AuthVersion);
        });
    }
}
