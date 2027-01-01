namespace CvReview.Api.Email;

public sealed record EmailMessage(string To, string Subject, string TextBody, string MessageId);

public interface IEmailSender
{
    Task SendAsync(EmailMessage email, CancellationToken ct);
}
