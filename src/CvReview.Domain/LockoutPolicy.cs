namespace CvReview.Domain;

/// <summary>When repeated wrong passwords lock an account, and for how long.</summary>
public sealed record LockoutPolicy(int MaxFailedAttempts, TimeSpan FailureWindow, TimeSpan LockoutDuration)
{
    // Get-only, so that a "with" expression cannot get around these checks.
    public int MaxFailedAttempts { get; } = MaxFailedAttempts >= 1
        ? MaxFailedAttempts
        : throw new ArgumentOutOfRangeException(nameof(MaxFailedAttempts));

    public TimeSpan FailureWindow { get; } = FailureWindow > TimeSpan.Zero
        ? FailureWindow
        : throw new ArgumentOutOfRangeException(nameof(FailureWindow));

    public TimeSpan LockoutDuration { get; } = LockoutDuration > TimeSpan.Zero
        ? LockoutDuration
        : throw new ArgumentOutOfRangeException(nameof(LockoutDuration));
}
