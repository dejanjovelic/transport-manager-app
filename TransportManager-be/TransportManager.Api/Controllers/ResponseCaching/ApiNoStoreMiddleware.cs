namespace TransportManager.Api.Controllers.ResponseCaching;

/// <summary>
/// Marks every <c>/api</c> response as not storable (ADR-0007). The headers are set when the
/// response starts, so they also cover responses produced outside controllers, such as
/// validation, authentication, and unknown-path rejections. No endpoint opts out.
/// </summary>
public sealed class ApiNoStoreMiddleware(RequestDelegate next)
{
    private static readonly PathString ApiPath = new("/api");

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments(ApiPath))
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers.CacheControl = "no-store";
                context.Response.Headers.Pragma = "no-cache";
                return Task.CompletedTask;
            });
        }

        return next(context);
    }
}
