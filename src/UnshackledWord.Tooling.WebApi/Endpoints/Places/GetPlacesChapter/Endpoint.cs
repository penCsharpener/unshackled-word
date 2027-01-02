using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.PlaceLocations;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.WebApi.PlaceLocations;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Places.GetPlacesChapter;

/// <summary>
/// The places of one Elberfelder chapter with their verses and locations (roadmap 0048.5). Public read; the general anonymous rate limit applies. A book
/// outside 1..66 is a 404, an installation without place locations answers with an empty list.
/// </summary>
public class Endpoint : Ep.Req<GetPlacesChapterRequest>.Res<GetPlacesChapterResponse>
{
    private readonly IPlacesChapterService _service;

    public Endpoint(IPlacesChapterService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("chapter/{BibleBookId:int}/{Chapter:int}");
        Group<RouteGroupConfig>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(GetPlacesChapterRequest req, CancellationToken ct)
    {
        var response = await _service.GetChapterAsync(req.BibleBookId, req.Chapter, ct);
        if (response is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        await Send.OkAsync(response, ct);
    }
}

public class GetPlacesChapterRequestValidator : Validator<GetPlacesChapterRequest>
{
    private static readonly Dictionary<int, BibleBook> Books = BibleBook.AllBooks;

    public GetPlacesChapterRequestValidator()
    {
        // An unknown book is no validation error: the endpoint answers 404 for it.
        RuleFor(x => x.Chapter)
            .Must((req, chapter) => !Books.TryGetValue(req.BibleBookId, out var book)
                                    || (chapter >= 1 && chapter <= book.VersesPerChapterHeb.Length))
            .WithMessage("Chapter does not exist in this book.");
    }
}
