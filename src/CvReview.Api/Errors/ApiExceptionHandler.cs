using System.Diagnostics;
using CvReview.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CvReview.Api.Errors;

public sealed class ApiExceptionHandler(IProblemDetailsService problemDetailsService, ILogger<ApiExceptionHandler> logger)
    : IExceptionHandler
{
    private const string UnexpectedErrorDetail = "An unexpected error occurred.";
    private const string DataExceptionDetail = "A value cannot be stored: it contains an invalid character or is out of range.";

    private static readonly Dictionary<string, int> DomainStatusCodes = new()
    {
        [DomainErrors.InvalidTransition] = StatusCodes.Status409Conflict,
        [DomainErrors.ApplicationClosed] = StatusCodes.Status409Conflict,
        [DomainErrors.NotApplicant] = StatusCodes.Status403Forbidden,
        [DomainErrors.NotAssignee] = StatusCodes.Status403Forbidden,
        [DomainErrors.WrongRole] = StatusCodes.Status403Forbidden,
        [DomainErrors.OwnApplication] = StatusCodes.Status403Forbidden,
        [DomainErrors.ReasonRequired] = StatusCodes.Status422UnprocessableEntity,
        [DomainErrors.NoDocuments] = StatusCodes.Status422UnprocessableEntity,
        [DomainErrors.TooManyDocuments] = StatusCodes.Status422UnprocessableEntity,
        [DomainErrors.InvalidInput] = StatusCodes.Status422UnprocessableEntity,
        [DomainErrors.DocumentNotFound] = StatusCodes.Status404NotFound,
    };

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // The client is gone: there is nobody to write a body to.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        var (status, code, detail) = Map(exception);
        var isServerError = status >= StatusCodes.Status500InternalServerError;
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        if (isServerError)
        {
            logger.LogError(
                exception,
                "Request {Method} {Path} failed with {Code}, traceId {TraceId}",
                httpContext.Request.Method, httpContext.Request.Path, code, traceId);
        }
        else
        {
            // No exception and no message here: they may carry user input.
            logger.LogInformation(
                "Request {Method} {Path} rejected with {Code}, traceId {TraceId}",
                httpContext.Request.Method, httpContext.Request.Path, code, traceId);
        }

        var problem = new ProblemDetails
        {
            Status = status,
            Title = ReasonPhrases.GetReasonPhrase(status),
            Detail = isServerError ? UnexpectedErrorDetail : detail ?? exception.Message,
        };
        problem.Extensions["code"] = code;

        await ProblemSetup.WriteAsync(problemDetailsService, httpContext, problem, exception, cancellationToken);
        return true;
    }

    // Detail null: the exception message is the detail.
    private static (int Status, string Code, string? Detail) Map(Exception exception) => exception switch
    {
        // A domain code missing from the table falls through to 500.
        DomainException domain when DomainStatusCodes.TryGetValue(domain.Code, out var status) => (status, domain.Code, null),
        ApiException api => (api.StatusCode, api.Code, null),
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, ApiErrorCodes.ConcurrencyConflict, null),
        // Thrown by the server while reading the body (too large, cut off, malformed): the request's fault.
        BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge }
            => (StatusCodes.Status413PayloadTooLarge, ApiErrorCodes.FileTooLarge, null),
        BadHttpRequestException { StatusCode: >= 400 and < 500 } badRequest
            => (badRequest.StatusCode, ApiErrorCodes.ValidationFailed, null),
        _ when PostgresErrorOf(exception) is { } postgres => MapPostgres(postgres),
        _ => (StatusCodes.Status500InternalServerError, ApiErrorCodes.InternalError, null),
    };

    // Thrown directly by a query, or wrapped by SaveChanges.
    private static PostgresException? PostgresErrorOf(Exception exception) =>
        exception as PostgresException ?? (exception as DbUpdateException)?.InnerException as PostgresException;

    private static (int Status, string Code, string? Detail) MapPostgres(PostgresException postgres) => postgres.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation => (StatusCodes.Status409Conflict, ApiErrorCodes.Duplicate, null),
        // Class 22 (data exception): input PostgreSQL refuses to store, e.g. \u0000 in jsonb or a number out of range.
        // The PostgreSQL message may quote the value, so it is not sent back.
        var state when state.StartsWith("22", StringComparison.Ordinal)
            => (StatusCodes.Status422UnprocessableEntity, DomainErrors.InvalidInput, DataExceptionDetail),
        _ => (StatusCodes.Status500InternalServerError, ApiErrorCodes.InternalError, null),
    };
}
