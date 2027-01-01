namespace CvReview.Api.Storage;

public interface IFileStorage
{
    Task SaveAsync(string storedFileName, Stream content, CancellationToken ct);

    Stream? OpenRead(string storedFileName);

    void Delete(string storedFileName);
}
