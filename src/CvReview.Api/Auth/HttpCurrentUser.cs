using System.Globalization;
using System.Security.Claims;
using CvReview.Api.Errors;
using CvReview.Domain;

namespace CvReview.Api.Auth;

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public long Id => TryReadId(accessor.HttpContext?.User, out var id) ? id : throw InvalidClaims();

    public UserRole Role => TryReadRole(accessor.HttpContext?.User, out var role) ? role : throw InvalidClaims();

    public Guid SessionId =>
        TryReadSessionId(accessor.HttpContext?.User, out var id) ? id : throw InvalidClaims();

    // Also used by AuthSetup when a token is validated, so that only tokens this class can read are accepted.
    internal static bool TryReadId(ClaimsPrincipal? user, out long id)
    {
        id = 0;
        return SingleClaim(user, "sub") is { } value
            && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }

    internal static bool TryReadRole(ClaimsPrincipal? user, out UserRole role)
    {
        role = default;
        var value = SingleClaim(user, "role");

        // Match by name only: Enum.TryParse would also accept "1" or "Student,Dean".
        var name = Enum.GetNames<UserRole>()
            .FirstOrDefault(n => string.Equals(n, value, StringComparison.OrdinalIgnoreCase));
        if (name is null)
        {
            return false;
        }

        role = Enum.Parse<UserRole>(name);
        return true;
    }

    internal static bool TryReadAuthVersion(ClaimsPrincipal? user, out long authVersion)
    {
        authVersion = 0;
        return SingleClaim(user, "auth_version") is { } value
            && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out authVersion);
    }

    internal static bool TryReadSessionId(ClaimsPrincipal? user, out Guid id)
    {
        id = Guid.Empty;
        return SingleClaim(user, "sid") is { } value && Guid.TryParseExact(value, "D", out id);
    }

    private static string? SingleClaim(ClaimsPrincipal? user, string type) =>
        user?.FindAll(type).Take(2).ToArray() is [var claim] ? claim.Value : null;

    private static ApiException InvalidClaims() =>
        new(StatusCodes.Status401Unauthorized, ApiErrorCodes.Unauthorized, "Invalid token claims.");
}
