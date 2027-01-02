namespace CvReview.Domain;

public sealed class User
{
    public long Id { get; private set; }
    public string Email { get; private set; } = null!;
    public string FullName { get; private set; } = null!;
    public string PasswordHash { get; private set; } = null!;
    public UserRole Role { get; private set; }
    public long AuthVersion { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; }
    public int FailedLoginCount { get; private set; }
    public DateTimeOffset? FirstFailedLoginAt { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }

    // Concurrency token, set by the database.
    public uint Version { get; private set; }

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

    public void SetInitialPasswordHash(string hash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        PasswordHash = hash;
    }

    public void ChangePasswordHash(string hash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        PasswordHash = hash;
        RevokeTokens();
    }

    public void ChangeRole(UserRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        if (Role == role)
        {
            return;
        }

        Role = role;
        RevokeTokens();
    }

    public void Deactivate()
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        RevokeTokens();
    }

    public void Activate()
    {
        if (IsActive)
        {
            return;
        }

        IsActive = true;
        RevokeTokens();
    }

    public bool IsLockedOut(DateTimeOffset now) => LockedUntil is { } until && now < until;

    /// <summary>Counts a wrong password. True when this attempt is the one that locks the account.</summary>
    public bool RecordFailedLogin(DateTimeOffset now, LockoutPolicy policy)
    {
        // Attempts during a lockout do not extend it.
        if (IsLockedOut(now))
        {
            return false;
        }

        if (FirstFailedLoginAt is not { } first || now - first >= policy.FailureWindow)
        {
            FailedLoginCount = 1;
            FirstFailedLoginAt = now;
        }
        else
        {
            FailedLoginCount++;
        }

        if (FailedLoginCount < policy.MaxFailedAttempts)
        {
            return false;
        }

        LockedUntil = now + policy.LockoutDuration;
        FailedLoginCount = 0;
        FirstFailedLoginAt = null;
        return true;
    }

    public void RecordSuccessfulLogin()
    {
        FailedLoginCount = 0;
        FirstFailedLoginAt = null;
        LockedUntil = null;
    }

    public void SignOutEverywhere() => RevokeTokens();

    private void RevokeTokens() => AuthVersion = checked(AuthVersion + 1);
}
