using Microsoft.AspNetCore.StaticFiles;

namespace TransportManager.Api.Controllers.ResponseCaching;

/// <summary>
/// Cache headers for the built frontend. <c>index.html</c> must be revalidated on every use, so a
/// release is picked up at once; it is served both by the static file middleware and by the
/// client-route fallback, and both use these options. Files under <c>assets/</c> carry a content
/// hash in their names, so a release never reuses a name and they may be cached for a year.
/// </summary>
public static class FrontendFileCaching
{
    private const string IndexFileName = "index.html";
    private const string IndexCacheControl = "no-cache";
    private const string AssetCacheControl = "public, max-age=31536000, immutable";
    private static readonly PathString AssetsPath = new("/assets");

    public static StaticFileOptions CreateStaticFileOptions() => new()
    {
        OnPrepareResponse = ApplyCacheHeaders
    };

    private static void ApplyCacheHeaders(StaticFileResponseContext context)
    {
        // Checked first: the fallback also serves index.html for paths under /assets that have no
        // file extension.
        if (string.Equals(context.File.Name, IndexFileName, StringComparison.OrdinalIgnoreCase))
        {
            context.Context.Response.Headers.CacheControl = IndexCacheControl;
        }
        else if (context.Context.Request.Path.StartsWithSegments(AssetsPath))
        {
            context.Context.Response.Headers.CacheControl = AssetCacheControl;
        }
    }
}
