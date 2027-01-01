using CvReview.Api.Email;
using CvReview.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CvReview.Api.Tests.Outbox;

public sealed class OutboxFactory : ApiFactory
{
    public FakeEmailSender EmailSender { get; } = new();
    public FailingSaveInterceptor SaveInterceptor { get; } = new();

    protected override IDictionary<string, string?> ExtraSettings => new Dictionary<string, string?>
    {
        ["Outbox:MaxAttempts"] = "3",
    };

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<IEmailSender>();
        services.AddSingleton<IEmailSender>(EmailSender);
        services.AddSingleton<IInterceptor>(SaveInterceptor);
    }
}
