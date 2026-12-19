using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.ReviewAddition;

/// <summary>Maintainer: confirms, edits or rejects one added form (roadmap 0037.10).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ReviewGrammarFormAdditionRequest, SaveGrammarFormAdditionResponse>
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
        Put("grammar-forms/additions/review");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Reviews one added form (`id`): action `confirm` (keeps form and origin; copied into LemmaForms, public), `edit` (`strongs`, `code`, `suffix`, `form`, `source`; null keeps the stored value; same checks as POST; saved confirmed as human) or `reject` (stays as a row, so the same form is not proposed again). Refreshes the group's `added` rows and logs `lemma_form_updated`. Answers the addition and the group (maintainer view). 400 for a bad action, code or letters, 404 for an unknown id, 409 when a proposal has become attested (only `reject` is allowed) or the edited form is attested or already added.");
    }

    public override async Task HandleAsync(ReviewGrammarFormAdditionRequest req, CancellationToken ct)
    {
        GrammarFormAdditionReviewAction action;
        switch (req.Action.Trim().ToLowerInvariant())
        {
            case "confirm":
                action = GrammarFormAdditionReviewAction.Confirm;
                break;
            case "edit":
                action = GrammarFormAdditionReviewAction.Edit;
                break;
            case "reject":
                action = GrammarFormAdditionReviewAction.Reject;
                break;
            default:
                AddError(r => r.Action, "Unknown action.");
                await Send.ErrorsAsync(StatusCodes.Status400BadRequest, ct);

                return;
        }

        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _service.ReviewAsync(req.Id, action, req.Strongs, req.Code, req.Suffix, req.Form, req.Source, actorId, ct);
        if (result.Outcome != GrammarFormAdditionOutcome.Saved)
        {
            AddError(result.Message ?? result.Outcome.ToString());
            await Send.ErrorsAsync(AdditionAnswers.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(await AdditionAnswers.BuildAsync(result.Addition!, _groups, _additions, ct), ct);
    }
}
