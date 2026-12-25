using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;

namespace UnshackledWord.Tooling.WebApi.Extensions;

/// <summary>
/// Response compression for the whole-book text only (roadmap 0040): it is large, public and holds no secrets, so compressing it over
/// HTTPS is safe. Other endpoints stay as they are (behind the production nginx, which compresses JSON itself).
/// </summary>
public static class BookTextCompressionExtensions
{
    private const string Path = "/api/elberfelder/bookText";

    public static IServiceCollection AddBookTextCompression(this IServiceCollection services)
    {
        // The default (Fastest) leaves Psalms at about 175 KB; Optimal brings it under the 120 KB aimed for.
        services.Configure<BrotliCompressionProviderOptions>(x => x.Level = CompressionLevel.Optimal);
        services.Configure<GzipCompressionProviderOptions>(x => x.Level = CompressionLevel.Optimal);
        return services.AddResponseCompression(x => x.EnableForHttps = true);
    }

    public static IApplicationBuilder UseBookTextCompression(this IApplicationBuilder app) =>
        app.UseWhen(context => context.Request.Path.StartsWithSegments(Path), branch => branch.UseResponseCompression());
}
