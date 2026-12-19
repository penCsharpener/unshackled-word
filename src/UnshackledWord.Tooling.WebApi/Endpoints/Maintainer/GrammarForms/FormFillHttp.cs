using UnshackledWord.Infrastructure.GrammarForms.FormFill;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms;

public static class FormFillHttp
{
    /// <summary>400 bad input, 404 nothing left to gloss.</summary>
    public static int StatusOf(FormFillOutcomeKind outcome) => outcome switch
    {
        FormFillOutcomeKind.NotFound => StatusCodes.Status404NotFound,
        FormFillOutcomeKind.BadRequest => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status200OK,
    };
}
