using CvReview.Api.Features.Applications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CvReview.Api.Features.Documents;

[ApiController]
[Authorize]
[Route("api/applications/{id:long}/documents")]
public sealed class DocumentsController(
    UploadDocumentUseCase upload,
    DownloadDocumentUseCase download,
    DeleteDocumentUseCase delete) : ControllerBase
{
    // Above the largest allowed Storage:MaxFileBytes, so the use case can answer file_too_large.
    private const int MaxRequestBytes = 53_000_000;

    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<ActionResult<DocumentDto>> Upload(long id, IFormFile? file, CancellationToken ct)
    {
        var dto = await upload.ExecuteAsync(id, file, ct);
        return Created($"/api/applications/{id}/documents/{dto.Id}/content", dto);
    }

    [HttpGet("{documentId:long}/content")]
    public async Task<IActionResult> Download(long id, long documentId, CancellationToken ct)
    {
        var result = await download.ExecuteAsync(id, documentId, ct);
        return File(result.Content, result.ContentType, result.FileName);
    }

    [HttpDelete("{documentId:long}")]
    public async Task<IActionResult> Delete(long id, long documentId, CancellationToken ct)
    {
        await delete.ExecuteAsync(id, documentId, ct);
        return NoContent();
    }
}
