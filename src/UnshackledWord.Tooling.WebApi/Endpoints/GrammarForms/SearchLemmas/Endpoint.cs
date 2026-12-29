using FastEndpoints;
using Microsoft.Extensions.Caching.Memory;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.GrammarForms;
using UnshackledWord.Tooling.WebApi.RateLimiting;

namespace UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms.SearchLemmas;

/// <summary>Public lemma picker of the Grammatik page (roadmap 0037.2).</summary>
[RateLimitGroup(RateLimitGroups.Search)]
public sealed class Endpoint : Endpoint<SearchGrammarLemmasRequest, SearchGrammarLemmasResponse>
{
    // The ranking runs over every group of a language (~14,000 rows, ~160 ms with the German gloss lookup): the list is read and folded once
    // per language and kept as long as a shared cache may keep the answer anyway, so typing in the picker never hits the database
    private static readonly HashSet<string> Languages = ["grc", "hbo", "arc"];
    private static readonly TimeSpan GroupsLifetime = TimeSpan.FromMinutes(5);

    private readonly ILemmaFormsReadRepository _repository;
    private readonly IMemoryCache _cache;

    public Endpoint(ILemmaFormsReadRepository repository, IMemoryCache cache)
    {
        _repository = repository;
        _cache = cache;
    }

    public override void Configure()
    {
        Get("lemmas");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Summary(s => s.Summary = "Lemma suggestions: q is split into tokens; a Strong's token (G3089, h6965b, G30 as prefix) filters on the base number or a variant, every other token matches lemma (accent-insensitive), transliteration a gloss word or an Elberfelder word that renders the number by prefix. Order: exact Strong's, exact lemma/transliteration, prefix or whole Elberfelder word, start of an Elberfelder word, then frequency. language = grc | hbo | arc, take 1 to 50 (default 20).");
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
        if (language is not null && !Languages.Contains(language))
        {
            // No group has another language; this also bounds the cache keys to four
            await Send.OkAsync(new SearchGrammarLemmasResponse(), ct);

            return;
        }

        var groups = await _cache.GetOrCreateAsync(
            $"grammar-lemma-groups:{language ?? "*"}",
            async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = GroupsLifetime;
                return LemmaSearch.Prepare(await _repository.GetGroupsAsync(language, CancellationToken.None),
                    await _repository.GetRenderingsAsync(language, CancellationToken.None));
            }) ?? [];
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
