using System.Security.Claims;
using System.Text;
using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.AddAddition;

/// <summary>Maintainer: adds an unattested form to a lemma group (roadmap 0037.6b).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SaveGrammarFormAdditionRequest, SaveGrammarFormAdditionResponse>
{
    private readonly GrammarFormAdditionService _service;
    private readonly ILemmaFormsReadRepository _groups;
    private readonly IGrammarFormAdditionRepository _additions;

    public Endpoint(GrammarFormAdditionService service, ILemmaFormsReadRepository groups, IGrammarFormAdditionRepository additions)
    {
        _service = service;
        _groups = groups;
        _additions = additions;
    }

    public override void Configure()
    {
        Post("grammar-forms/additions");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Adds a form that the texts do not attest to a lemma group (`lemmaKey`, `strongs` (may be empty for a group with one variant), `code`, `suffix` (Hebrew only), `form`, `source`). The code must decode to the group's part of speech and to a paradigm group, the form must be letters of the language. Written to LemmaFormAdditions as confirmed/human (the same form as an open or rejected AI proposal confirms that row), copied into LemmaForms as corpus `added` in the same transaction, logged in the admin log (`lemma_form_added`). Answers the addition and the updated group (as GET grammar/lemmas/{lemmaKey}). 400 for a bad code, suffix, variant or letters; 404 for an unknown lemma; 409 when the form is attested by a confirmed row (NT, OT, confirmed LXX; message `belegt (N Stelle/Stellen)`) or already added (`bereits ergänzt`).");
    }

    public override async Task HandleAsync(SaveGrammarFormAdditionRequest req, CancellationToken ct)
    {
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _service.AddAsync(req.LemmaKey.Normalize(NormalizationForm.FormC).Trim(), req.Strongs, req.Code, req.Suffix, req.Form, req.Source, actorId, req.Gloss, ct);
        if (result.Outcome != GrammarFormAdditionOutcome.Saved)
        {
            AddError(result.Message ?? result.Outcome.ToString());
            await Send.ErrorsAsync(AdditionAnswers.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(await AdditionAnswers.BuildAsync(result.Addition!, _groups, _additions, ct), ct);
    }
}
