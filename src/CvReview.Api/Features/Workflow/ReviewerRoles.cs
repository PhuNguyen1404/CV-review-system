using CvReview.Domain;

namespace CvReview.Api.Features.Workflow;

/// <summary>The roles allowed on reviewer endpoints (BE-1), in the form <c>[Authorize(Roles = ...)]</c> takes.</summary>
public static class ReviewerRoles
{
    public const string Names = nameof(UserRole.Lecturer) + "," + nameof(UserRole.Dean);
}
