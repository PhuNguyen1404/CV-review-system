using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Api.Features.Applications;
using CvReview.Api.Storage;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Features.Documents;

public sealed record DownloadResult(Stream Content, string ContentType, string FileName);

public sealed class DownloadDocumentUseCase(
    AppDbContext db,
    ICurrentUser currentUser,
    IFileStorage storage,
    ILogger<DownloadDocumentUseCase> logger) : IUseCase
{
    public async Task<DownloadResult> ExecuteAsync(long id, long documentId, CancellationToken ct)
    {
        // A document is only reachable through an application the user may see (BE-2).
        var visible = await db.Applications.AsNoTracking().VisibleTo(currentUser).AnyAsync(a => a.Id == id, ct);
        if (!visible)
        {
            throw NotFound("Application not found.");
        }

        var document = await db.Documents.AsNoTracking()
            .SingleOrDefaultAsync(d => d.Id == documentId && d.ApplicationId == id, ct)
            ?? throw NotFound("Document not found.");

        var content = storage.OpenRead(document.StoredFileName);
        if (content is null)
        {
            logger.LogError("Stored file missing for document {DocumentId}", document.Id);
            throw new ApiException(
                StatusCodes.Status404NotFound, ApiErrorCodes.FileMissing, "The file is no longer available.");
        }

        return new DownloadResult(content, document.ContentType, document.OriginalFileName);
    }

    private static ApiException NotFound(string message) =>
        new(StatusCodes.Status404NotFound, ApiErrorCodes.NotFound, message);
}
