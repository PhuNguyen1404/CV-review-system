using CvReview.Domain;

namespace CvReview.Api.Auth;

public interface IAuthTokenStateValidator
{
    Task<bool> IsCurrentAsync(long userId, UserRole role, long authVersion, Guid sessionId, CancellationToken ct);
}
