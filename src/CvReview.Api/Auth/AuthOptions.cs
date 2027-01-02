using CvReview.Domain;

namespace CvReview.Api.Auth;

public sealed class LockoutOptions
{
    public const string SectionName = "Auth:Lockout";

    public int MaxFailedAttempts { get; set; } = 5;

    public int FailureWindowMinutes { get; set; } = 15;

    public int LockoutMinutes { get; set; } = 15;

    public LockoutPolicy ToPolicy() => new(
        MaxFailedAttempts,
        TimeSpan.FromMinutes(FailureWindowMinutes),
        TimeSpan.FromMinutes(LockoutMinutes));
}
