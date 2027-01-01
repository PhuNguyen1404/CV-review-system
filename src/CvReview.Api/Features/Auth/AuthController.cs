using CvReview.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CvReview.Api.Features.Auth;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(LoginUseCase login, GetCurrentUserUseCase getCurrentUser) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken ct) =>
        await login.ExecuteAsync(request, ct);

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<MeResponse>> Me(CancellationToken ct) =>
        await getCurrentUser.ExecuteAsync(ct);
}
