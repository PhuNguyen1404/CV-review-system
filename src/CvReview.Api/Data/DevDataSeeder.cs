using CvReview.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Data;

public static class DevDataSeeder
{
    private static readonly (string Email, string FullName, UserRole Role)[] Users =
    [
        ("student1@example.edu", "Nguyễn Văn An", UserRole.Student),
        ("student2@example.edu", "Trần Thị Bình", UserRole.Student),
        ("lecturer1@example.edu", "Lê Văn Cường", UserRole.Lecturer),
        ("lecturer2@example.edu", "Phạm Thị Dung", UserRole.Lecturer),
        ("dean1@example.edu", "Hoàng Văn Em", UserRole.Dean),
    ];

    public static async Task SeedAsync(
        AppDbContext db,
        IPasswordHasher<User> hasher,
        string? defaultPassword,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (await db.Users.AnyAsync(ct))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(defaultPassword))
        {
            throw new InvalidOperationException("Seed:DefaultPassword is required to seed users.");
        }

        var now = clock.GetUtcNow();
        foreach (var (email, fullName, role) in Users)
        {
            var user = new User(email, fullName, "", role, now);
            user.SetInitialPasswordHash(hasher.HashPassword(user, defaultPassword));
            db.Users.Add(user);
        }

        await db.SaveChangesAsync(ct);
    }
}
