using FastEndpoints;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.GrammarForms;
using UnshackledWord.Tooling.WebApi.RateLimiting;

namespace UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms.SearchLemmas;

/// <summary>Public lemma picker of the Grammatik page (roadmap 0037.2).</summary>
[RateLimitGroup(RateLimitGroups.Search)]
public sealed class Endpoint : Endpoint<SearchGrammarLemmasRequest, SearchGrammarLemmasResponse>
{
    private readonly ILemmaFormsReadRepository _repository;

    public Endpoint(ILemmaFormsReadRepository repository)
    {
        _repository = repository;
    }

    public override void Configure()
    {
        Get("lemmas");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Summary(s => s.Summary = "Lemma suggestions: q is split into tokens; a Strong's token (G3089, h6965b, G30 as prefix) filters on the base number or a variant, every other token matches lemma (accent-insensitive), transliteration or a gloss word by prefix. Order: exact Strong's, exact lemma/transliteration, prefix, then frequency. language = grc | hbo | arc, take 1 to 50 (default 20).");
    }

    public override async Task HandleAsync(SearchGrammarLemmasRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "public, max-age=300";
        var query = LemmaSearchQuery.Parse(req.Q);
        if (query.IsEmpty)
        {
            await Send.OkAsync(new SearchGrammarLemmasResponse(), ct);

            return;
        }

        var language = string.IsNullOrWhiteSpace(req.Language) ? null : req.Language.Trim().ToLowerInvariant();
        var groups = await _repository.GetGroupsAsync(language, ct);
        var hits = LemmaSearch.Rank(groups, query, req.Take is > 0 ? req.Take : LemmaSearch.DefaultTake);

        await Send.OkAsync(new SearchGrammarLemmasResponse
        {
            Hits = [.. hits.Select(g => new GrammarLemmaHitResponse
            {
                LemmaKey = g.LemmaKey,
                Language = g.Language,
                Strongs = g.BaseStrongs,
                Lemma = g.Lemma,
                Transliteration = g.Transliteration,
                Gloss = string.IsNullOrWhiteSpace(g.GlossDe) ? g.Gloss : g.GlossDe,
                GlossLanguage = string.IsNullOrWhiteSpace(g.GlossDe) ? "en" : "de",
                PartOfSpeech = g.PartOfSpeech,
                Count = g.Total,
            })],
        }, ct);
    }
}
