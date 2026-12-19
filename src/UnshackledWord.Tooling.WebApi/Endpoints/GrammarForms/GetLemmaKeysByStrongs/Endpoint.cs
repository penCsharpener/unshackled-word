using FastEndpoints;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.GrammarForms;
using UnshackledWord.Tooling.WebApi.RateLimiting;

namespace UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms.GetLemmaKeysByStrongs;

/// <summary>Public exact lookup of the lemma groups of one Strong's number (roadmap 0037.8f): the Strong's page and the word detail link to the paradigm only when a group exists.</summary>
[RateLimitGroup(RateLimitGroups.Search)]
public sealed class Endpoint : Endpoint<GetGrammarLemmaKeysByStrongsRequest, GetGrammarLemmaKeysByStrongsResponse>
{
    private readonly ILemmaFormsReadRepository _repository;

    public Endpoint(ILemmaFormsReadRepository repository)
    {
        _repository = repository;
    }

    public override void Configure()
    {
        Get("strongs/{strongs}/lemmas");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Summary(s => s.Summary = "The lemma keys of the groups whose base number or variants contain this Strong's number exactly (G3089, H7200, H6965I); an empty list when there is no group. Use the key with GET grammar/lemmas/{lemmaKey} or the page /grammar/:lemmaKey.");
    }

    public override async Task HandleAsync(GetGrammarLemmaKeysByStrongsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "public, max-age=300";
        var keys = await _repository.FindLemmaKeysByStrongsAsync(req.Strongs.Trim().ToUpperInvariant(), ct);

        await Send.OkAsync(new GetGrammarLemmaKeysByStrongsResponse { LemmaKeys = [.. keys] }, ct);
    }
}
