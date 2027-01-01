namespace CvReview.Domain;

public sealed class User
{
    public long Id { get; private set; }
    public string Email { get; private set; } = null!;
    public string FullName { get; private set; } = null!;
    public string PasswordHash { get; private set; } = null!;
    public UserRole Role { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    // For EF Core materialization.
    private User()
    {
    }

    public User(string email, string fullName, string passwordHash, UserRole role, DateTimeOffset now)
    {
        Email = email.Trim().ToLowerInvariant();
        FullName = fullName;
        PasswordHash = passwordHash;
        Role = role;
        CreatedAt = now;
    }

    public void SetPasswordHash(string hash) => PasswordHash = hash;
}
