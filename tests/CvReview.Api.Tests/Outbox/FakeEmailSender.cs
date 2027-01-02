using System.Collections.Concurrent;
using CvReview.Api.Email;

namespace CvReview.Api.Tests.Outbox;

public sealed class FakeEmailSender : IEmailSender
{
    public ConcurrentQueue<EmailMessage> Attempts { get; } = new();
    public ConcurrentQueue<EmailMessage> Sent { get; } = new();
    public Func<EmailMessage, Exception?> FailWith { get; set; } = _ => null;
    public Func<EmailMessage, CancellationToken, Task>? BeforeSend { get; set; }

    public async Task SendAsync(EmailMessage email, CancellationToken ct)
    {
        Attempts.Enqueue(email);
        if (BeforeSend is not null)
        {
            await BeforeSend(email, ct);
        }

        ct.ThrowIfCancellationRequested();
        var exception = FailWith(email);
        if (exception is not null)
        {
            throw exception;
        }

        Sent.Enqueue(email);
    }
}
