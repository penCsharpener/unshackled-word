using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms;
using GetLemmaEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms.GetLemma.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms;

/// <summary>Shared answers of the additions endpoints (roadmap 0037.6b): status code per outcome and the response with the group's updated sections (maintainer view: with proposed additions, 0037.10).</summary>
internal static class AdditionAnswers
{
    public static int StatusOf(GrammarFormAdditionOutcome outcome) => outcome switch
    {
        GrammarFormAdditionOutcome.NotFound => StatusCodes.Status404NotFound,
        GrammarFormAdditionOutcome.Invalid => StatusCodes.Status400BadRequest,
        GrammarFormAdditionOutcome.Attested or GrammarFormAdditionOutcome.Duplicate => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status200OK,
    };

    public static async Task<SaveGrammarFormAdditionResponse> BuildAsync(GrammarFormAddition addition, ILemmaFormsReadRepository groups, IGrammarFormAdditionRepository additions,
        CancellationToken ct)
    {
        var group = await groups.FindGroupAsync(addition.LemmaKey, ct);
        var forms = group is null ? [] : await groups.GetFormsAsync(group.Id, ct);
        var glosses = group is null ? [] : await groups.GetGlossesAsync(addition.LemmaKey, true, ct);
        var proposed = group is null ? [] : await additions.ListAsync(group.LemmaKey, ct);

        return new SaveGrammarFormAdditionResponse
        {
            Addition = GrammarFormAdditionResponses.From(addition),
            Lemma = group is null ? null : GetLemmaEndpoint.Build(group, GetLemmaEndpoint.WithProposed(group, forms, proposed), glosses)
        };
    }
}
