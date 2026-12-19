using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms;

/// <summary>Shared answers of the additions endpoints (roadmap 0037.6b): status code per outcome and the response with the group's updated sections.</summary>
internal static class AdditionAnswers
{
    public static int StatusOf(GrammarFormAdditionOutcome outcome) => outcome switch
    {
        GrammarFormAdditionOutcome.NotFound => StatusCodes.Status404NotFound,
        GrammarFormAdditionOutcome.Invalid => StatusCodes.Status400BadRequest,
        GrammarFormAdditionOutcome.Attested or GrammarFormAdditionOutcome.Duplicate => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status200OK,
    };

    public static async Task<SaveGrammarFormAdditionResponse> BuildAsync(GrammarFormAddition addition, ILemmaFormsReadRepository groups, CancellationToken ct)
    {
        var group = await groups.FindGroupAsync(addition.LemmaKey, ct);
        var forms = group is null ? [] : await groups.GetFormsAsync(group.Id, ct);
        var glosses = group is null ? [] : await groups.GetGlossesAsync(addition.LemmaKey, true, ct);

        return new SaveGrammarFormAdditionResponse
        {
            Addition = new GrammarFormAdditionResponse
            {
                Id = addition.Id,
                LemmaKey = addition.LemmaKey,
                Strongs = addition.Strongs,
                Code = addition.Code,
                Suffix = addition.Suffix.Length == 0 ? null : addition.Suffix,
                Form = addition.Form,
                FormKey = addition.FormKey,
                Source = addition.Source,
                UpdatedAt = addition.UpdatedAt
            },
            Lemma = group is null ? null : UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms.GetLemma.Endpoint.Build(group, forms, glosses)
        };
    }
}
