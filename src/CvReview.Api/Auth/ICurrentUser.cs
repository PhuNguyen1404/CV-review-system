using CvReview.Domain;

namespace CvReview.Api.Auth;

public interface ICurrentUser
{
    long Id { get; }

    UserRole Role { get; }

    // The session the access token belongs to.
    Guid SessionId { get; }
}
