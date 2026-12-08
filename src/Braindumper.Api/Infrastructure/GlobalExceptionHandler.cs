using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Braindumper.Api.Infrastructure;

internal sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        IProblemDetailsService problemDetailsService,
        IHostEnvironment environment,
        ILogger<GlobalExceptionHandler> logger)
    {
        ArgumentNullException.ThrowIfNull(problemDetailsService);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logger);

        _problemDetailsService = problemDetailsService;
        _environment = environment;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is BadHttpRequestException badRequest)
        {
            ApiLog.BadHttpRequest(_logger, httpContext.Request.Method, httpContext.Request.Path, badRequest.Message);
            return await WriteProblemAsync(
                httpContext,
                badRequest.StatusCode,
                "Invalid request payload",
                badRequest.Message,
                "http.bad_request",
                cancellationToken);
        }

        ApiLog.UnhandledRequestException(_logger, httpContext.Request.Method, httpContext.Request.Path, exception);
        string detail = _environment.IsDevelopment()
            ? exception.Message
            : "An unexpected server error occurred.";

        return await WriteProblemAsync(
            httpContext,
            StatusCodes.Status500InternalServerError,
            "Internal server error",
            detail,
            "http.unexpected_error",
            cancellationToken);
    }

    private async ValueTask<bool> WriteProblemAsync(
        HttpContext httpContext,
        int statusCode,
        string title,
        string detail,
        string errorCode,
        CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = statusCode;

        ProblemDetails problem = new()
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path,
            Type = $"https://braindumper.local/errors/{errorCode}"
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem
        });
    }
}
