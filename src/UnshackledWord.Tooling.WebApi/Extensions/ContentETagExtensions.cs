using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Net.Http.Headers;

namespace UnshackledWord.Tooling.WebApi.Extensions;

public static class ContentETagExtensions
{
    /// <summary>
    /// For a public read that may change at any time: nothing is kept on the server, the client keeps its copy and revalidates it each time
    /// against a hash of the content. Sets the headers and returns true when the client's copy is current (answer 304). The ETag is weak,
    /// since the bytes differ per encoding.
    /// </summary>
    public static bool MatchesContentETag<T>(this HttpContext context, T response)
    {
        var etag = new EntityTagHeaderValue($"\"{Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(response)))}\"", isWeak: true);
        context.Response.Headers.CacheControl = "public, no-cache";
        context.Response.Headers.ETag = etag.ToString();
        return context.Request.GetTypedHeaders().IfNoneMatch.Any(x => x.Compare(etag, useStrongComparison: false));
    }
}
