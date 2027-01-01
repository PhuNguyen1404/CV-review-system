using CvReview.Api.Auth;
using CvReview.Domain;

namespace CvReview.Api.Features.Applications;

public static class ApplicationAccess
{
    public static IQueryable<Application> VisibleTo(this IQueryable<Application> q, ICurrentUser user)
    {
        var userId = user.Id;

        return user.Role switch
        {
            UserRole.Student => q.Where(a => a.ApplicantId == userId),
            UserRole.Lecturer or UserRole.Dean =>
                q.Where(a => a.ApplicantId == userId || a.Status != ApplicationStatus.Draft),
            // Deny by default (C-17).
            _ => q.Where(_ => false),
        };
    }
}
