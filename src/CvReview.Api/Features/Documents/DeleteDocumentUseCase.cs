using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Features.Applications;
using CvReview.Api.Storage;

namespace CvReview.Api.Features.Documents;

public sealed class DeleteDocumentUseCase(
    AppDbContext db,
    ApplicationLoader loader,
    ICurrentUser currentUser,
    IFileStorage storage,
    TimeProvider clock,
    ILogger<DeleteDocumentUseCase> logger) : IUseCase
{
    public async Task ExecuteAsync(long id, long documentId, CancellationToken ct)
    {
        var application = await loader.GetForChangeAsync(id, null, includeDocuments: true, ct);
        var document = application.RemoveDocument(currentUser.Id, documentId, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);

        // The record is gone first: a file that cannot be removed is only an orphan (docs/tech-debt.md).
        try
        {
            storage.Delete(document.StoredFileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete the file of document {DocumentId}", documentId);
        }
    }
}
