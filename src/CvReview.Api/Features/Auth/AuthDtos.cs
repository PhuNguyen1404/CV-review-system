using System.ComponentModel.DataAnnotations;

namespace CvReview.Api.Features.Auth;

// The attributes target the constructor parameters: MVC rejects validation metadata on record properties.
public sealed record LoginRequest(
    [Required, MaxLength(254)] string Email,
    [Required, MaxLength(200)] string Password);

public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt);

public sealed record MeResponse(long Id, string FullName, string Role);
