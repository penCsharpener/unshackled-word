using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.OriginalText;
using UnshackledWord.Domain.WebApi.Elberfelder.GetOriginalText;
using UnshackledWord.Tooling.WebApi.Extensions;

namespace UnshackledWord.Tooling.WebApi.Endpoints.OriginalText;

/// <summary>The original text of a whole book (roadmap 0042), public.</summary>
public class Endpoint : Ep.Req<GetOriginalTextRequest>.Res<GetOriginalTextResponse>
{
    private readonly IOriginalTextService _service;

    public Endpoint(IOriginalTextService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("originalText/{BibleBookId:int}");
    }

    public override async Task HandleAsync(GetOriginalTextRequest req, CancellationToken ct)
    {
        var response = req.Text == GetOriginalTextValidator.Lxx
            ? await _service.GetLxxAsync(req.BibleBookId, req.Form ?? "th", ct)
            : await _service.GetOriginalAsync(req.BibleBookId, ct);

        if (HttpContext.MatchesContentETag(response))
        {
            await Send.ResultAsync(TypedResults.StatusCode(StatusCodes.Status304NotModified));
            return;
        }

        await Send.OkAsync(response, ct);
    }
}

public class GetOriginalTextValidator : Validator<GetOriginalTextRequest>
{
    public const string Lxx = "lxx";

    public GetOriginalTextValidator()
    {
        RuleFor(x => x.BibleBookId).InclusiveBetween(1, 66);
        RuleFor(x => x.Text).Must(x => x is null or "original" or Lxx).WithMessage("text must be 'original' or 'lxx'.");
        RuleFor(x => x.Form).Must(x => x is null or "og" or "th").WithMessage("form must be 'og' or 'th'.");
        RuleFor(x => x.BibleBookId).LessThanOrEqualTo(39).When(x => x.Text == Lxx)
            .WithMessage("The LXX covers the Old Testament only (books 1-39).");
    }
}
