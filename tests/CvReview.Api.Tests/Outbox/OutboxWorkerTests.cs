using CvReview.Api.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace CvReview.Api.Tests.Outbox;

public sealed class OutboxWorkerTests
{
    [Fact]
    public async Task DispatcherFailure_DoesNotStopWorkerFromPollingAgain()
    {
        var dispatcher = new FailingThenIdleDispatcher();
        var services = new ServiceCollection();
        services.AddScoped<IOutboxDispatcher>(_ => dispatcher);
        using var provider = services.BuildServiceProvider();
        var clock = new FakeTimeProvider();
        var worker = new OutboxWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new OutboxOptions { PollIntervalSeconds = 1 }),
            clock,
            NullLogger<OutboxWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await dispatcher.FirstCall.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(50);
        clock.Advance(TimeSpan.FromSeconds(1));
        await dispatcher.SecondCall.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(2, dispatcher.Calls);
    }

    private sealed class FailingThenIdleDispatcher : IOutboxDispatcher
    {
        private readonly TaskCompletionSource firstCall =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource secondCall =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task FirstCall => firstCall.Task;
        public Task SecondCall => secondCall.Task;
        public int Calls { get; private set; }

        public Task<int> ProcessBatchAsync(CancellationToken ct)
        {
            Calls++;
            if (Calls == 1)
            {
                firstCall.TrySetResult();
                throw new InvalidOperationException("Simulated database failure");
            }

            secondCall.TrySetResult();
            return Task.FromResult(0);
        }
    }
}
