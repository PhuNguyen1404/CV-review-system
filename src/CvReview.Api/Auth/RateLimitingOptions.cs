namespace CvReview.Api.Auth;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public int LoginPermitPerMinute { get; set; } = 10;

    public int RefreshPermitPerMinute { get; set; } = 30;
}
