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

    [HttpPost("claim")]
    [Authorize(Roles = ReviewerRoles.Names)]
    public async Task<ActionResult<ApplicationStateDto>> Claim(
        long id,
        RowVersionRequest request,
        [FromServices] ClaimApplicationUseCase claim,
        CancellationToken ct) =>
        await claim.ExecuteAsync(id, request, ct);

    [HttpPost("approve")]
    [Authorize(Roles = ReviewerRoles.Names)]
    public async Task<ActionResult<ApplicationStateDto>> Approve(
        long id,
        ApproveRequest request,
        [FromServices] ApproveApplicationUseCase approve,
        CancellationToken ct) =>
        await approve.ExecuteAsync(id, request, ct);

    [HttpPost("reject")]
    [Authorize(Roles = ReviewerRoles.Names)]
    public async Task<ActionResult<ApplicationStateDto>> Reject(
        long id,
        ReasonRequest request,
        [FromServices] RejectApplicationUseCase reject,
        CancellationToken ct) =>
        await reject.ExecuteAsync(id, request, ct);

    [HttpPost("request-info")]
    [Authorize(Roles = ReviewerRoles.Names)]
    public async Task<ActionResult<ApplicationStateDto>> RequestInfo(
        long id,
        ReasonRequest request,
        [FromServices] RequestInfoUseCase requestInfo,
        CancellationToken ct) =>
        await requestInfo.ExecuteAsync(id, request, ct);

    [HttpPost("resubmit")]
    public async Task<ActionResult<ApplicationStateDto>> Resubmit(
        long id,
        RowVersionRequest request,
        [FromServices] ResubmitApplicationUseCase resubmit,
        CancellationToken ct) =>
        await resubmit.ExecuteAsync(id, request, ct);
}
