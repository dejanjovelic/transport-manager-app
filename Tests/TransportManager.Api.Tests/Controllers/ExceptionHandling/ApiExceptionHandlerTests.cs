using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using TransportManager.Api.Controllers.ExceptionHandling;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers.ExceptionHandling;

public sealed class ApiExceptionHandlerTests
{
    private const string Code = "SAMPLE_CODE";
    private const string Message = "Primer poruke za korisnika.";

    public static TheoryData<Exception, int> Rejections => new()
    {
        { new BadRequestException(Code, Message), StatusCodes.Status400BadRequest },
        { new ForbiddenException(Code, Message), StatusCodes.Status403Forbidden },
        { new NotFoundException(Code, Message), StatusCodes.Status404NotFound },
        { new ConflictException(Code, Message), StatusCodes.Status409Conflict },
        { new ServiceUnavailableException(Code, Message), StatusCodes.Status503ServiceUnavailable }
    };

    [Theory]
    [MemberData(nameof(Rejections))]
    public async Task Rejection_returns_its_status_with_its_code_and_message_and_is_not_logged_as_error(
        Exception exception,
        int expectedStatus)
    {
        var (handled, context, logs) = await HandleAsync(exception);

        Assert.True(handled);
        Assert.Equal(expectedStatus, context.Response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string> { ["code"] = Code, ["message"] = Message },
            ReadBody(context));
        Assert.DoesNotContain(logs.Records, record => record.Level >= LogLevel.Error);
    }

    [Fact]
    public async Task Unexpected_exception_returns_500_without_detail_and_is_logged_once_as_error()
    {
        var exception = new InvalidOperationException("internal-detail-marker");

        var (handled, context, logs) = await HandleAsync(exception);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["code"] = "UNEXPECTED_ERROR",
                ["message"] = "Došlo je do neočekivane greške na serveru."
            },
            ReadBody(context));
        var error = Assert.Single(logs.Records, record => record.Level >= LogLevel.Error);
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Same(exception, error.Exception);
        Assert.Contains("GET /api/sample", error.Message, StringComparison.Ordinal);
    }

    private static async Task<(bool Handled, DefaultHttpContext Context, ListLoggerProvider Logs)> HandleAsync(
        Exception exception)
    {
        var logs = new ListLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder
            .SetMinimumLevel(LogLevel.Trace)
            .AddProvider(logs));
        var handler = new ApiExceptionHandler(loggerFactory.CreateLogger<ApiExceptionHandler>());
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/api/sample";
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);
        return (handled, context, logs);
    }

    private static Dictionary<string, string> ReadBody(HttpContext context)
    {
        Assert.StartsWith("application/json", context.Response.ContentType, StringComparison.Ordinal);
        context.Response.Body.Position = 0;
        var body = JsonSerializer.Deserialize<Dictionary<string, string>>(context.Response.Body);
        Assert.NotNull(body);
        return body;
    }
}
