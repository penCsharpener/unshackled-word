using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;

namespace UnshackledWord.Tooling.WebApi.Extensions;

/// <summary>
/// Response compression for the large public reads of the book view only (roadmap 0040): the whole-book text, the original text (0042) and
/// the column starts of a printed edition. They hold no secrets and reflect no input, so compressing them over HTTPS is safe. Other endpoints stay as they are
/// (behind the production nginx, which compresses JSON itself).
/// </summary>
public static class BookTextCompressionExtensions
{
    private const string BookText = "/api/elberfelder/bookText";
    private const string PrintLayouts = "/api/printLayouts";
    private const string OriginalText = "/api/originalText";

    public static IServiceCollection AddBookTextCompression(this IServiceCollection services)
    {
        // The default (Fastest) leaves Psalms at about 175 KB; Optimal brings it under the 120 KB aimed for.
        services.Configure<BrotliCompressionProviderOptions>(x => x.Level = CompressionLevel.Optimal);
        services.Configure<GzipCompressionProviderOptions>(x => x.Level = CompressionLevel.Optimal);
        return services.AddResponseCompression(x => x.EnableForHttps = true);
    }

    public static IApplicationBuilder UseBookTextCompression(this IApplicationBuilder app) =>
        app.UseWhen(context => IsCompressed(context.Request.Path), branch => branch.UseResponseCompression());

    public static bool IsCompressed(PathString path) =>
        path.StartsWithSegments(BookText)
        || path.StartsWithSegments(OriginalText)
        || (path.StartsWithSegments(PrintLayouts) && path.Value!.EndsWith("/columns", StringComparison.OrdinalIgnoreCase));
}
