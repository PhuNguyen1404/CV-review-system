using CvReview.Api.Errors;

namespace CvReview.Api.Features;

public static class Paging
{
    public const int MaxPageSize = 100;

    private const int DefaultPage = 1;
    private const int DefaultPageSize = 20;

    public static (int Page, int PageSize) Validate(int? page, int? pageSize)
    {
        var pageNumber = page ?? DefaultPage;
        var size = pageSize ?? DefaultPageSize;
        if (pageNumber < 1 || size is < 1 or > MaxPageSize)
        {
            throw new ApiException(
                StatusCodes.Status400BadRequest,
                ApiErrorCodes.ValidationFailed,
                "page must be >= 1 and pageSize between 1 and 100.");
        }

        return (pageNumber, size);
    }
}
