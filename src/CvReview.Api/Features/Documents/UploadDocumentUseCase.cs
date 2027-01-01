using CvReview.Api.Auth;
using CvReview.Api.Data;
using CvReview.Api.Errors;
using CvReview.Api.Features.Applications;
using CvReview.Api.Storage;
using CvReview.Domain;
using Microsoft.Extensions.Options;

namespace CvReview.Api.Features.Documents;

public sealed class UploadDocumentUseCase(
    AppDbContext db,
    ApplicationLoader loader,
    ICurrentUser currentUser,
    IFileStorage storage,
    IOptions<StorageOptions> storageOptions,
    TimeProvider clock,
    ILogger<UploadDocumentUseCase> logger) : IUseCase
{
    private const int MaxFileNameLength = 255;

    public async Task<DocumentDto> ExecuteAsync(long id, IFormFile? file, CancellationToken ct)
    {
        // Cheap checks first, the disk last.
        if (file is null || file.Length == 0)
        {
            throw new ApiException(
                StatusCodes.Status422UnprocessableEntity, ApiErrorCodes.EmptyFile, "A non-empty file is required.");
        }

        if (file.Length > storageOptions.Value.MaxFileBytes)
        {
            throw new ApiException(
                StatusCodes.Status413PayloadTooLarge, ApiErrorCodes.FileTooLarge, "File exceeds the size limit.");
        }

        var fileName = CleanFileName(file.FileName);
        if (!FileTypes.TryGet(Path.GetExtension(fileName), out var info))
        {
            throw UnsupportedFileType();
        }

        await EnsureSignatureAsync(file, info, ct);

        var application = await loader.GetForChangeAsync(id, null, includeDocuments: true, ct);
        var storedName = LocalFileStorage.NewStoredFileName(info.Extension);

        // The domain rules run before anything is written to disk.
        var document = application.AddDocument(
            currentUser.Id, fileName, storedName, info.ContentType, file.Length, clock.GetUtcNow());

        await using (var content = file.OpenReadStream())
        {
            await storage.SaveAsync(storedName, content, ct);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            // No record, no file (C-7).
            DeleteUnsaved(storedName, id);
            throw;
        }

        logger.LogInformation("Document {DocumentId} uploaded to application {ApplicationId}", document.Id, id);
        return DocumentDto.From(document);
    }

    private static string CleanFileName(string clientName)
    {
        var name = new string(Path.GetFileName(clientName).Where(c => !char.IsControl(c)).ToArray()).Trim();

        return name.Length is 0 or > MaxFileNameLength
            ? throw new DomainException(DomainErrors.InvalidInput, "Invalid file name.")
            : name;
    }

    private static async Task EnsureSignatureAsync(IFormFile file, FileTypeInfo info, CancellationToken ct)
    {
        var header = new byte[FileTypes.HeaderBytes];
        int read;
        await using (var stream = file.OpenReadStream())
        {
            read = await stream.ReadAtLeastAsync(header, FileTypes.HeaderBytes, throwOnEndOfStream: false, ct);
        }

        if (!FileTypes.MatchesSignature(info, header.AsSpan(0, read)))
        {
            throw UnsupportedFileType();
        }
    }

    private static ApiException UnsupportedFileType() => new(
        StatusCodes.Status422UnprocessableEntity, ApiErrorCodes.UnsupportedFileType, "File type is not allowed.");

    private void DeleteUnsaved(string storedName, long applicationId)
    {
        try
        {
            storage.Delete(storedName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Must not replace the save failure, which decides the response.
            logger.LogWarning(ex, "Orphan file left for application {ApplicationId}", applicationId);
        }
    }
}
