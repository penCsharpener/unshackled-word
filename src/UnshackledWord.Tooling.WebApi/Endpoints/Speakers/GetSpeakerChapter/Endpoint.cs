using System.Security.Cryptography;
using System.Text.Json;
using FastEndpoints;
using FluentValidation;
using Microsoft.Net.Http.Headers;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers.GetSpeakerChapter;

/// <summary>
/// Who speaks in one Elberfelder chapter (roadmap 0041.4): German and original word ranges. Public read with a weak ETag; the general anonymous rate
/// limit applies. A book outside 1..66 is a 404, an installation without speaker data answers with empty lists.
/// </summary>
public class Endpoint : Ep.Req<GetSpeakerChapterRequest>.Res<GetSpeakerChapterResponse>
{
    private readonly ISpeakerChapterReadService _service;

    public Endpoint(ISpeakerChapterReadService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("chapter/{BibleBookId:int}/{Chapter:int}");
        Group<RouteGroupConfig>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(GetSpeakerChapterRequest req, CancellationToken ct)
    {
        var response = await _service.GetChapterAsync(req.BibleBookId, req.Chapter, req.Level, token: ct);
        if (response is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        // the text changes with revision saves and the speakers with imports, so the client revalidates against a hash of the content (as bookText does)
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

public class GetSpeakerChapterRequestValidator : Validator<GetSpeakerChapterRequest>
{
    private static readonly Dictionary<int, BibleBook> Books = BibleBook.AllBooks;

    public GetSpeakerChapterRequestValidator()
    {
        // An unknown book is no validation error: the endpoint answers 404 for it.
        RuleFor(x => x.Chapter)
            .Must((req, chapter) => !Books.TryGetValue(req.BibleBookId, out var book)
                                    || (chapter >= 1 && chapter <= book.VersesPerChapterHeb.Length))
            .WithMessage("Chapter does not exist in this book.");
        RuleFor(x => x.Level).InclusiveBetween(0, 1000);
    }
}
