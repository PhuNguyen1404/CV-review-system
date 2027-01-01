using CvReview.Api.Features.Applications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CvReview.Api.Features.Workflow;

[ApiController]
[Authorize]
[Route("api/applications/{id:long}")]
public sealed class WorkflowController : ControllerBase
{
    [HttpPost("submit")]
    public async Task<ActionResult<ApplicationStateDto>> Submit(
        long id,
        RowVersionRequest request,
        [FromServices] SubmitApplicationUseCase submit,
        CancellationToken ct) =>
        await submit.ExecuteAsync(id, request, ct);
}
