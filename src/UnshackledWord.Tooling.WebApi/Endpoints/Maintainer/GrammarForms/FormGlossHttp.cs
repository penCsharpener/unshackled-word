using UnshackledWord.Infrastructure.GrammarForms.Glosses;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms;

public static class FormGlossHttp
{
    /// <summary>400 bad input, 404 nothing left to gloss.</summary>
    public static int StatusOf(FormGlossOutcome outcome) => outcome switch
    {
        FormGlossOutcome.NotFound => StatusCodes.Status404NotFound,
        FormGlossOutcome.BadRequest => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status200OK,
    };
}
