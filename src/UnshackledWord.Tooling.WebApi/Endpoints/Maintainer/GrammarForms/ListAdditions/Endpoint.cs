using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.ListAdditions;

/// <summary>Maintainer: the added forms of one lemma group with id and source, so the Grammatik page can edit or remove them (roadmap 0037.6bf).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListGrammarFormAdditionsRequest, ListGrammarFormAdditionsResponse>
{
    private readonly IGrammarFormAdditionRepository _repository;

    public Endpoint(IGrammarFormAdditionRepository repository) => _repository = repository;

    public override void Configure()
    {
        Get("grammar-forms/additions");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "The added forms of the lemma group `lemmaKey` (id, strongs, code, suffix, form, form key, source); the public lemma read carries only the corpus `added`, this carries what editing needs.");
    }

    public override async Task HandleAsync(ListGrammarFormAdditionsRequest req, CancellationToken ct)
    {
        var rows = await _repository.ListAsync(req.LemmaKey, ct);
        await Send.OkAsync(new ListGrammarFormAdditionsResponse
        {
            Additions = [.. rows.Select(a => new GrammarFormAdditionResponse
            {
                Id = a.Id,
                LemmaKey = a.LemmaKey,
                Strongs = a.Strongs,
                Code = a.Code,
                Suffix = a.Suffix.Length == 0 ? null : a.Suffix,
                Form = a.Form,
                FormKey = a.FormKey,
                Source = a.Source,
                UpdatedAt = a.UpdatedAt
            })]
        }, ct);
    }
}
