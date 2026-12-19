using FastEndpoints;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Elberfelder.GetStrongsOccurrences;
using UnshackledWord.Domain.WebApi.GrammarForms;
using UnshackledWord.Tooling.WebApi.RateLimiting;

namespace UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms.GetOccurrences;

/// <summary>Public verse hits of one form of a lemma group (roadmap 0037.4): the NT/OT occurrences reader narrowed to code, form key and Hebrew suffix.</summary>
[RateLimitGroup(RateLimitGroups.Search)]
public sealed class Endpoint : Endpoint<GetGrammarOccurrencesRequest, GetStrongsOccurrencesResponse>
{
    private readonly IGrammarOccurrenceService _service;

    public Endpoint(IGrammarOccurrenceService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("lemmas/{lemmaKey}/occurrences");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Summary(s => s.Summary = "Verse hits (reference, Elb1871 verse with the mapped German word marked, original verse) of one form: lemma group (lemmaKey like 'G3089 λύω', URL-encoded), morphology code and form key, 30 per page. corpus: nt (Greek, default) or ot (Hebrew/Aramaic, default); suffix: the Hebrew pronominal suffix of the form (3ms); status: confirmed (default) or proposed. 404 for an unknown lemma key, 400 for an invalid parameter.");
    }

    public override async Task HandleAsync(GetGrammarOccurrencesRequest req, CancellationToken ct)
    {
        var outcome = await _service.GetAsync(req.LemmaKey, req.Code, req.FormKey, req.Corpus, req.Status, req.Page, req.Suffix, ct);
        if (outcome.NotFound)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        if (outcome.Response is null)
        {
            AddError(outcome.Error ?? "request", "Invalid parameter.");
            await Send.ErrorsAsync(400, ct);

            return;
        }

        HttpContext.Response.Headers.CacheControl = req.Corpus == "lxx" ? "public, max-age=60" : "public, max-age=3600";
        await Send.OkAsync(outcome.Response, ct);
    }
}
