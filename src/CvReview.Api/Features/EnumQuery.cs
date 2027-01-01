using CvReview.Api.Errors;

namespace CvReview.Api.Features;

public static class EnumQuery
{
    public static TEnum? Parse<TEnum>(string? value, string parameterName)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        // Compare against the names only: Enum.TryParse would also accept "1".
        foreach (var name in Enum.GetNames<TEnum>())
        {
            if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase))
            {
                return Enum.Parse<TEnum>(name);
            }
        }

        throw new ApiException(
            StatusCodes.Status400BadRequest,
            ApiErrorCodes.ValidationFailed,
            $"Unknown value for '{parameterName}'.");
    }
}
