using Microsoft.AspNetCore.Diagnostics;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Exceptions;

namespace TransportManager.Api.Controllers.ExceptionHandling;

/// <summary>
/// Turns every exception that reaches the pipeline into an <see cref="ApiErrorDto"/> response.
/// Expected rejections keep their code and message; anything else is logged once and reported
/// as <c>500 UNEXPECTED_ERROR</c> without internal detail. <c>SQLITE_BUSY</c> is deliberately
/// not mapped here: a service that retries decides what exhausted retries mean.
/// </summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    internal static readonly ApiErrorDto UnexpectedError = new(
        "UNEXPECTED_ERROR",
        "Došlo je do neočekivane greške na serveru.");

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var statusCode = exception switch
        {
            BadRequestException => StatusCodes.Status400BadRequest,
            ForbiddenException => StatusCodes.Status403Forbidden,
            NotFoundException => StatusCodes.Status404NotFound,
            ConflictException => StatusCodes.Status409Conflict,
            ServiceUnavailableException => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError
        };

        ApiErrorDto error;
        if (statusCode == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(
                exception,
                "Unexpected error while processing {Method} {Path}",
                httpContext.Request.Method,
                httpContext.Request.Path);
            error = UnexpectedError;
        }
        else
        {
            var rejection = (ApplicationRejectionException)exception;
            error = new ApiErrorDto(rejection.Code, rejection.Message);
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(error, cancellationToken);
        return true;
    }
}
