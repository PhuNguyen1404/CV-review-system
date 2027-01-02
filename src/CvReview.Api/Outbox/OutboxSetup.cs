using CvReview.Api.Email;

namespace CvReview.Api.Outbox;

public static class OutboxSetup
{
    public static IServiceCollection AddOutbox(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<OutboxOptions>()
            .Bind(config.GetSection(OutboxOptions.SectionName))
            .Validate(o => o.PollIntervalSeconds is >= 1 and <= 300,
                "Outbox:PollIntervalSeconds must be between 1 and 300.")
            .Validate(o => o.BatchSize is >= 1 and <= 100,
                "Outbox:BatchSize must be between 1 and 100.")
            .Validate(o => o.LeaseSeconds is >= 10 and <= 3600,
                "Outbox:LeaseSeconds must be between 10 and 3600.")
            .Validate(o => o.MaxAttempts is >= 1 and <= 50,
                "Outbox:MaxAttempts must be between 1 and 50.")
            .Validate(o => o.BaseDelaySeconds is >= 1 and <= 3600,
                "Outbox:BaseDelaySeconds must be between 1 and 3600.")
            .Validate(o => o.MaxDelaySeconds is >= 1 and <= 3600,
                "Outbox:MaxDelaySeconds must be between 1 and 3600.")
            .Validate(o => o.MaxDelaySeconds >= o.BaseDelaySeconds,
                "Outbox:MaxDelaySeconds must be greater than or equal to Outbox:BaseDelaySeconds.")
            .ValidateOnStart();

        services.AddOptions<EmailOptions>()
            .Bind(config.GetSection(EmailOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.SmtpHost), "Email:SmtpHost is required.")
            .Validate(o => o.SmtpPort is >= 1 and <= 65535, "Email:SmtpPort must be between 1 and 65535.")
            .Validate(
                o => System.Net.Mail.MailAddress.TryCreate(o.FromAddress, out _),
                "Email:FromAddress must be a valid email address.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.FromName), "Email:FromName is required.")
            .Validate(o => o.TimeoutSeconds is >= 1 and <= 120, "Email:TimeoutSeconds must be between 1 and 120.")
            .ValidateOnStart();

        services.AddScoped<IOutboxDispatcher, OutboxDispatcher>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<StatusEmailComposer>();

        if (config.GetValue("Outbox:Enabled", true))
        {
            services.AddHostedService<OutboxWorker>();
        }

        return services;
    }
}
