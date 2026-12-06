using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.PutEntry;

/// <summary>Saves a human set, confirmed at once (roadmap 0034.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<PutCompositionEntryRequest, CompositionEntryResponse>
{
    private readonly CompositionReviewService _service;

    public Endpoint(CompositionReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("composition/entries/{strongs}");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Saves a human composition set for the entry (outcome links, primitive, foreign or unknown; parts in reading order, the same shape as the AI answer). It is validated by the AI answer validator (keys in the lexicon, language and kind rules, closed prefix table, stem last) and by the cycle check, then written confirmed with source human and the signed-in user in one transaction. It replaces the confirmed set of any source and discards a proposal of the key; later AI runs and text re-parses never touch a human set. 400 for a broken set or a cycle (messages in errors), 404 for a key outside the lexicon.");
    }

    public override async Task HandleAsync(PutCompositionEntryRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _service.SaveHumanAsync(req, userId, ct);

        if (result.Outcome != CompositionReviewOutcome.Ok)
        {
            foreach (var error in result.Errors)
            {
                AddError(error);
            }

            await Send.ErrorsAsync(CompositionReviewHttp.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(result.Value!, ct);
    }
}

public sealed class Validator : Validator<PutCompositionEntryRequest>
{
    public Validator()
    {
        RuleFor(x => x.Strongs).Must(StrongsComposition.IsValidKey).WithMessage("strongs must be a Strong's key such as G0094 or H1254A.");
        RuleFor(x => x.Outcome).Must(o => o is not null && StrongsComposition.Outcomes.Contains(o.Trim())).WithMessage("outcome must be links, primitive, foreign or unknown.");
        RuleFor(x => x.Note).MaximumLength(CompositionAnswerValidator.MaxNoteLength);
        RuleFor(x => x.Parts).NotNull().Must(p => p is null || p.Count <= CompositionReviewService.MaxParts).WithMessage($"At most {CompositionReviewService.MaxParts} parts are allowed.");
        RuleFor(x => x.Parts).NotEmpty().When(x => x.Outcome?.Trim() == StrongsComposition.Links).WithMessage("Outcome links needs at least one part.");
        RuleFor(x => x.Parts).Empty().When(x => x.Outcome is not null && x.Outcome.Trim() != StrongsComposition.Links).WithMessage("Only the outcome links has parts.");
        RuleForEach(x => x.Parts).ChildRules(p =>
        {
            p.RuleFor(i => i.Kind).Must(k => k is not null && StrongsComposition.Kinds.Contains(k.Trim())).WithMessage($"kind must be one of {string.Join(", ", StrongsComposition.Kinds)}.");
            p.RuleFor(i => i).Must(i => string.IsNullOrWhiteSpace(i.Key) != string.IsNullOrWhiteSpace(i.Form)).WithMessage("A part needs either a key or a form, not both.");
            p.RuleFor(i => i.Key).Must(StrongsComposition.IsValidKey).When(i => !string.IsNullOrWhiteSpace(i.Key)).WithMessage("key must be a Strong's key such as G1909.");
            p.RuleFor(i => i.Form).MaximumLength(30);
        }).When(x => x.Parts is not null);
    }
}
