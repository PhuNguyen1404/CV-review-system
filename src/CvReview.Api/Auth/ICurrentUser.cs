using CvReview.Domain;

namespace CvReview.Api.Auth;

public interface ICurrentUser
{
    long Id { get; }

    UserRole Role { get; }
}
