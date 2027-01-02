namespace CvReview.Api.Errors;

public static class ApiErrorCodes
{
    public const string NotFound = "not_found";
    public const string Unauthorized = "unauthorized";
    public const string Forbidden = "forbidden";
    public const string MethodNotAllowed = "method_not_allowed";
    public const string ValidationFailed = "validation_failed";
    public const string InvalidCredentials = "invalid_credentials";
    public const string InvalidRefreshToken = "invalid_refresh_token";
    public const string RateLimited = "rate_limited";
    public const string ConcurrencyConflict = "concurrency_conflict";
    public const string Duplicate = "duplicate";
    public const string InternalError = "internal_error";
    public const string UnsupportedFileType = "unsupported_file_type";
    public const string FileTooLarge = "file_too_large";
    public const string EmptyFile = "empty_file";
    public const string FileMissing = "file_missing";
    public const string UnknownApplicationType = "unknown_application_type";
}
