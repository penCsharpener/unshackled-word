using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.WebApi.Lxx;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Lxx.GetLxxChapter;

/// <summary>
/// The Septuagint (Swete text, Rahlfs labels) for one Elberfelder chapter (roadmap 0028.4), with word tags (0028.5): confirmed for everyone, proposed
/// ones as well for Admin/Maintainer. The links from MACULA (0043.5) only for those who may see them. Public read; the general anonymous rate limit applies.
/// </summary>
public class Endpoint : Ep.Req<GetLxxChapterRequest>.Res<GetLxxChapterResponse>
{
    private readonly ILxxChapterReadService _service;
    private readonly LxxEquivalentResolver _lxxEquivalents;

    public Endpoint(ILxxChapterReadService service, LxxEquivalentResolver lxxEquivalents)
    {
        _service = service;
        _lxxEquivalents = lxxEquivalents;
    }

    public override void Configure()
    {
        Get("chapter/{BibleBookId:int}/{Chapter:int}");
        Group<RouteGroupConfig>();
        AllowAnonymous();
    }

    public override async Task<GetLxxChapterResponse> ExecuteAsync(GetLxxChapterRequest req, CancellationToken ct)
    {
        // The answer depends on the caller's role, and a confirmed tag must show on the next request.
        HttpContext.Response.Headers.CacheControl = "private, no-cache";
        var chapter = await _service.GetChapterAsync(req.BibleBookId, req.Chapter, User.HasWriteRole(), ct);
        if (User.MaySeeLxxEquivalents())
        {
            await _lxxEquivalents.AddToAsync(chapter, ct);
        }

        return chapter;
    }
}

public class GetLxxChapterRequestValidator : Validator<GetLxxChapterRequest>
{
    private static readonly Dictionary<int, BibleBook> Books = BibleBook.AllBooks;

    public GetLxxChapterRequestValidator()
    {
        RuleFor(x => x.BibleBookId).InclusiveBetween(1, 39).WithMessage("The Septuagint covers the Old Testament books 1..39.");
        RuleFor(x => x.Chapter)
            .Must((req, chapter) => Books.TryGetValue(req.BibleBookId, out var book)
                                    && chapter >= 1
                                    && chapter <= book.VersesPerChapterHeb.Length)
            .WithMessage("Chapter does not exist in this book.");
    }
}
