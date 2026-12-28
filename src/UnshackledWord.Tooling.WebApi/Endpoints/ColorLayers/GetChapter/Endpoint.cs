using System.Security.Cryptography;
using System.Text.Json;
using FastEndpoints;
using Microsoft.Net.Http.Headers;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.GetChapter;

/// <summary>What one colour layer shows in one chapter (roadmap 0044.4). Public.</summary>
public sealed class Endpoint : ColorLayerEndpoint<GetColorChapterRequest, ColorChapterResponse>
{
    private readonly ColorChapterService _service;

    public Endpoint(ColorChapterService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("{id:int}/chapter/{bibleBookId:int}/{chapter:int}");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Description(b => b.Produces<ColorChapterResponse>(200).Produces(304).ProducesProblem(400).ProducesProblem(404));
        Summary(s => s.Summary = "What to draw in one chapter for one layer. `level` as in chapterWords (default 200). Weak ETag; 404 also for a hidden layer the caller may not see.");
    }

    public override async Task HandleAsync(GetColorChapterRequest req, CancellationToken ct)
    {
        var response = await _service.GetAsync(Viewer, req.Id, req.BibleBookId, req.Chapter, req.Level, ct);
        if (response is null)
        {
            NoStore();
            await SendRefusalAsync(new ColorWriteResult(ColorWriteStatus.NotFound), ct);

            return;
        }

        // what a hidden layer shows depends on the session
        if (response.Hidden)
        {
            NoStore();
        }
        else
        {
            HttpContext.Response.Headers.CacheControl = "public, no-cache";
            var etag = new EntityTagHeaderValue($"\"{Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(response)))}\"", isWeak: true);
            HttpContext.Response.Headers.ETag = etag.ToString();
            if (HttpContext.Request.GetTypedHeaders().IfNoneMatch.Any(x => x.Compare(etag, useStrongComparison: false)))
            {
                await Send.ResultAsync(TypedResults.StatusCode(StatusCodes.Status304NotModified));

                return;
            }
        }

        await Send.OkAsync(response, ct);
    }
}

public sealed class Validator : Validator<GetColorChapterRequest>
{
    public Validator()
    {
        Include(new GetColorChapterRequestValidator());
    }
}
