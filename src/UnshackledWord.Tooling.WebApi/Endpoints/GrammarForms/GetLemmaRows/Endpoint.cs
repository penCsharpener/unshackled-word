using System.Text;
using FastEndpoints;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.GrammarForms;
using UnshackledWord.Tooling.WebApi.RateLimiting;

namespace UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms.GetLemmaRows;

/// <summary>Public flat list of all <c>LemmaForms</c> rows of a lemma group: the "Datenzeilen" block (roadmap 0037.2f).</summary>
[RateLimitGroup(RateLimitGroups.Search)]
public sealed class Endpoint : Endpoint<GetGrammarLemmaRequest, GetGrammarLemmaRowsResponse>
{
    private readonly ILemmaFormsReadRepository _repository;

    public Endpoint(ILemmaFormsReadRepository repository)
    {
        _repository = repository;
    }

    public override void Configure()
    {
        Get("lemmas/{lemmaKey}/rows");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Summary(s => s.Summary = "All LemmaForms rows of one lemma group (lemmaKey like 'G3089 λύω', URL-encoded) as a flat list in paradigm order, with corpus, status, code, decoded keys, form, spellings and occurrences. 404 for an unknown key.");
    }

    public override async Task HandleAsync(GetGrammarLemmaRequest req, CancellationToken ct)
    {
        var group = await _repository.FindGroupAsync(req.LemmaKey.Normalize(NormalizationForm.FormC).Trim(), ct);
        if (group is null)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        HttpContext.Response.Headers.CacheControl = "public, max-age=300";
        var forms = await _repository.GetFormsAsync(group.Id, ct);
        var order = ParadigmGroup.All.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);

        await Send.OkAsync(new GetGrammarLemmaRowsResponse
        {
            Rows = [.. forms
                .OrderBy(f => order.GetValueOrDefault(f.ParadigmGroup, int.MaxValue))
                .Select(GetLemma.Endpoint.ToRow)],
        }, ct);
    }
}
