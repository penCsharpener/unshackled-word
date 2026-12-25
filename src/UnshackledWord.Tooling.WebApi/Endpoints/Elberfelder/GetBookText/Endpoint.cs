using System.Security.Cryptography;
using System.Text.Json;
using FastEndpoints;
using FluentValidation;
using Microsoft.Net.Http.Headers;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.WebApi.Elberfelder.GetBookText;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Elberfelder.GetBookText;

public class Endpoint : Ep.Req<GetBookTextRequest>.Res<GetBookTextResponse>
{
    private readonly IDbReader _reader;

    public Endpoint(IDbReader reader)
    {
        _reader = reader;
    }

    public override void Configure()
    {
        Get("bookText/{BibleBookId:int}");
        Group<RouteGroupConfig>();
    }

    public override async Task HandleAsync(GetBookTextRequest req, CancellationToken ct)
    {
        var response = new GetBookTextResponse
        {
            BibleBookId = req.BibleBookId,
            Verses = await BookTextQuery.ReadAsync(_reader, req.BibleBookId, req.Level)
        };

        // The text changes with revision saves, maintainer jobs and CLI imports (another process), so nothing is kept on the server:
        // the client keeps its copy and revalidates it each time against a hash of the content. Weak, since the bytes differ per encoding.
        var etag = new EntityTagHeaderValue($"\"{Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(response)))}\"", isWeak: true);
        HttpContext.Response.Headers.CacheControl = "public, no-cache";
        HttpContext.Response.Headers.ETag = etag.ToString();

        if (HttpContext.Request.GetTypedHeaders().IfNoneMatch.Any(x => x.Compare(etag, useStrongComparison: false)))
        {
            await Send.ResultAsync(TypedResults.StatusCode(StatusCodes.Status304NotModified));
            return;
        }

        await Send.OkAsync(response, ct);
    }
}

public class GetBookTextValidator : Validator<GetBookTextRequest>
{
    public GetBookTextValidator()
    {
        RuleFor(x => x.BibleBookId).InclusiveBetween(1, 66);
        RuleFor(x => x.Level).InclusiveBetween(0, 1000);
    }
}
