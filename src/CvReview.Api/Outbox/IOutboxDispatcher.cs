namespace CvReview.Api.Outbox;

public interface IOutboxDispatcher
{
    Task<int> ProcessBatchAsync(CancellationToken ct);
}
