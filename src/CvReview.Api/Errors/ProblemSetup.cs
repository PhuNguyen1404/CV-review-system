using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace CvReview.Api.Errors;

public static class ProblemSetup
{
    private const string ProblemContentType = "application/problem+json";

    public static IServiceCollection AddApiProblems(this IServiceCollection services)
    {
        services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx => Enrich(ctx.HttpContext, ctx.ProblemDetails));
        services.AddExceptionHandler<ApiExceptionHandler>();
        // PostConfigure: AddControllers runs later and would overwrite a plain Configure.
        services.PostConfigure<ApiBehaviorOptions>(o => o.InvalidModelStateResponseFactory = InvalidModelState);
        return services;
    }

    internal static async ValueTask WriteAsync(
        IProblemDetailsService problemDetailsService,
        HttpContext httpContext,
        ProblemDetails problem,
        Exception? exception,
        CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        var written = await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });

        // The writer declines when Accept excludes JSON; the error shape must not depend on that.
        if (!written)
        {
            Enrich(httpContext, problem);
            await httpContext.Response.WriteAsJsonAsync(problem, options: null, ProblemContentType, cancellationToken);
        }
    }

    private static void Enrich(HttpContext httpContext, ProblemDetails problem)
    {
        var status = problem.Status ?? httpContext.Response.StatusCode;

        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        problem.Extensions.TryAdd("code", CodeFor(status));
        problem.Extensions.TryAdd(
            "retryable",
            status == StatusCodes.Status429TooManyRequests || status >= StatusCodes.Status500InternalServerError);
    }

    private static string CodeFor(int status) => status switch
    {
        StatusCodes.Status401Unauthorized => ApiErrorCodes.Unauthorized,
        StatusCodes.Status403Forbidden => ApiErrorCodes.Forbidden,
        StatusCodes.Status404NotFound => ApiErrorCodes.NotFound,
        StatusCodes.Status405MethodNotAllowed => ApiErrorCodes.MethodNotAllowed,
        StatusCodes.Status413PayloadTooLarge => ApiErrorCodes.FileTooLarge,
        StatusCodes.Status429TooManyRequests => ApiErrorCodes.RateLimited,
        >= StatusCodes.Status500InternalServerError => ApiErrorCodes.InternalError,
        _ => ApiErrorCodes.ValidationFailed,
    };

    private static IActionResult InvalidModelState(ActionContext context)
    {
        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateValidationProblemDetails(
            context.HttpContext, context.ModelState, StatusCodes.Status400BadRequest);
        problem.Extensions["code"] = ApiErrorCodes.ValidationFailed;
        problem.Extensions.TryAdd("retryable", false);

        return new BadRequestObjectResult(problem) { ContentTypes = { ProblemContentType } };
    }
}
