using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace CvReview.Api.Tests.Infrastructure;

/// <summary>Makes the next save fail once, as a lost database would.</summary>
public sealed class FailingSaveInterceptor : SaveChangesInterceptor
{
    public bool FailNext { get; set; }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ThrowIfArmed();
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ThrowIfArmed();
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ThrowIfArmed()
    {
        if (FailNext)
        {
            FailNext = false;
            throw new InvalidOperationException("Simulated save failure");
        }
    }
}

public class FailingSaveFactory : ApiFactory
{
    public FailingSaveInterceptor Interceptor { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<IInterceptor>(Interceptor);
}
