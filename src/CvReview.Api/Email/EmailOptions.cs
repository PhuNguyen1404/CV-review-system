namespace CvReview.Api.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string SmtpHost { get; set; } = "localhost";
    public int SmtpPort { get; set; } = 1025;
    public bool UseStartTls { get; set; }
    public string FromAddress { get; set; } = "no-reply@cvreview.local";
    public string FromName { get; set; } = "CvReview";
    public int TimeoutSeconds { get; set; } = 15;
}
