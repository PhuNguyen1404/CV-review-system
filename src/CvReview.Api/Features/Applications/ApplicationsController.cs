using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CvReview.Api.Features.Applications;

[ApiController]
[Route("api")]
[Authorize]
public sealed class ApplicationsController : ControllerBase
{
    [HttpPost("applications")]
    [ProducesResponseType(typeof(ApplicationStateDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ApplicationStateDto>> Create(
        [FromBody] CreateApplicationRequest request,
        [FromServices] CreateApplicationUseCase useCase,
        CancellationToken ct)
    {
        var state = await useCase.ExecuteAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = state.Id }, state);
    }

    [HttpGet("applications/{id:long}", Name = "GetApplication")]
    [ProducesResponseType(typeof(ApplicationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApplicationDetailDto>> GetById(
        long id,
        [FromServices] GetApplicationUseCase useCase,
        CancellationToken ct) =>
        await useCase.ExecuteAsync(id, ct);

    [HttpPut("applications/{id:long}")]
    [ProducesResponseType(typeof(ApplicationStateDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ApplicationStateDto>> Update(
        long id,
        [FromBody] UpdateApplicationRequest request,
        [FromServices] UpdateApplicationUseCase useCase,
        CancellationToken ct) =>
        await useCase.ExecuteAsync(id, request, ct);

    [HttpGet("me/applications")]
    [ProducesResponseType(typeof(PagedResult<ApplicationSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ApplicationSummaryDto>>> ListMine(
        [FromQuery] string? status,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] ListMyApplicationsUseCase useCase,
        CancellationToken ct) =>
        await useCase.ExecuteAsync(status, page, pageSize, ct);
}
