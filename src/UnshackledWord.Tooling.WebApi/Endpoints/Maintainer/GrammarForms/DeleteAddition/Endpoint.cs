using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.DeleteAddition;

/// <summary>Maintainer: removes an added form (roadmap 0037.6b).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<DeleteGrammarFormAdditionRequest, SaveGrammarFormAdditionResponse>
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
        Delete("grammar-forms/additions/{id}");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Removes an added form: deletes the LemmaFormAdditions row, refreshes the group's `added` rows and logs `lemma_form_removed` in one transaction. Answers the removed addition and the updated group. 404 for an unknown id.");
    }

    public override async Task HandleAsync(DeleteGrammarFormAdditionRequest req, CancellationToken ct)
    {
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _service.DeleteAsync(req.Id, actorId, ct);
        if (result.Outcome != GrammarFormAdditionOutcome.Saved)
        {
            AddError(result.Message ?? result.Outcome.ToString());
            await Send.ErrorsAsync(AdditionAnswers.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(await AdditionAnswers.BuildAsync(result.Addition!, _groups, _additions, ct), ct);
    }
}
