using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.UpdateAddition;

/// <summary>Maintainer: changes an added form (roadmap 0037.6b).</summary>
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
        Put("grammar-forms/additions/{id}");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Changes an added form (`strongs`, `code`, `suffix`, `form`, `source`; the lemma stays). Same checks as POST; saves it confirmed as human (also a proposal, roadmap 0037.10); refreshes the group's `added` rows and logs `lemma_form_updated` (before/after) in one transaction. Answers the addition and the updated group. 400 for a bad code or letters, 404 for an unknown id, 409 when attested or already added.");
    }

    public override async Task HandleAsync(SaveGrammarFormAdditionRequest req, CancellationToken ct)
    {
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _service.UpdateAsync(req.Id, req.Strongs, req.Code, req.Suffix, req.Form, req.Source, actorId, ct);
        if (result.Outcome != GrammarFormAdditionOutcome.Saved)
        {
            AddError(result.Message ?? result.Outcome.ToString());
            await Send.ErrorsAsync(AdditionAnswers.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(await AdditionAnswers.BuildAsync(result.Addition!, _groups, _additions, ct), ct);
    }
}
