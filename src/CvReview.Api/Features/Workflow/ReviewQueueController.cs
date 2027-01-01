using CvReview.Api.Features.Applications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CvReview.Api.Features.Workflow;

[ApiController]
[Authorize]
[Route("api")]
public sealed class ReviewQueueController : ControllerBase
{
    [HttpGet("me/review-queue")]
    [Authorize(Roles = ReviewerRoles.Names)]
    [ProducesResponseType(typeof(PagedResult<ApplicationSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<ApplicationSummaryDto>>> ListQueue(
        [FromQuery] string? status,
        [FromQuery] bool? assignedToMe,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] ListReviewQueueUseCase useCase,
        CancellationToken ct) =>
        await useCase.ExecuteAsync(status, assignedToMe, page, pageSize, ct);

    [HttpGet("applications/{id:long}/history")]
    [ProducesResponseType(typeof(IReadOnlyList<AuditEntryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<AuditEntryDto>> GetHistory(
        long id,
        [FromServices] GetApplicationHistoryUseCase useCase,
        CancellationToken ct) =>
        await useCase.ExecuteAsync(id, ct);
}
