using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace CvReview.Api.Email;

public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(EmailMessage email, CancellationToken ct)
    {
        var settings = options.Value;
        var message = new MimeMessage
        {
            MessageId = email.MessageId,
            Subject = email.Subject,
            Body = new TextPart("plain") { Text = email.TextBody }
        };
        message.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(email.To));

        using var client = new SmtpClient { Timeout = settings.TimeoutSeconds * 1000 };
        var socketOptions = settings.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
        await client.ConnectAsync(settings.SmtpHost, settings.SmtpPort, socketOptions, ct);
        await MailKit.IMailTransportExtensions.SendAsync(client, message, ct);
        await client.DisconnectAsync(true, ct);
    }
}
