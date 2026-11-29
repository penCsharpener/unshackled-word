using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.WebApi.Syntax;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Syntax.GetSyntaxChapter;

/// <summary>
/// The MACULA syntax (heads, labels, referents, implied subjects) of one Elberfelder chapter (roadmap 0033.5), keyed by the STEP words of the original
/// panel. Public read; the general anonymous rate limit applies. A book outside 1..66 is a 404, an empty MACULA table an empty verse list.
/// </summary>
public class Endpoint : Ep.Req<GetSyntaxChapterRequest>.Res<GetSyntaxChapterResponse>
{
    private readonly ISyntaxChapterReadService _service;

    public Endpoint(ISyntaxChapterReadService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("chapter/{BibleBookId:int}/{Chapter:int}");
        Group<RouteGroupConfig>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(GetSyntaxChapterRequest req, CancellationToken ct)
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

public class GetSyntaxChapterRequestValidator : Validator<GetSyntaxChapterRequest>
{
    private static readonly Dictionary<int, BibleBook> Books = BibleBook.AllBooks;

    public GetSyntaxChapterRequestValidator()
    {
        // An unknown book is no validation error: the endpoint answers 404 for it.
        RuleFor(x => x.Chapter)
            .Must((req, chapter) => !Books.TryGetValue(req.BibleBookId, out var book)
                                    || (chapter >= 1 && chapter <= book.VersesPerChapterHeb.Length))
            .WithMessage("Chapter does not exist in this book.");
    }
}
