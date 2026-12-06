using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Infrastructure.StrongsGerman;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman;

public static class StrongsGermanHttp
{
    /// <summary>400 bad input, 404 nothing to translate, 502 the provider call failed.</summary>
    public static int StatusOf(StrongsGermanOutcome outcome) => outcome switch
    {
        StrongsGermanOutcome.NotFound => StatusCodes.Status404NotFound,
        StrongsGermanOutcome.ProviderFailed => StatusCodes.Status502BadGateway,
        StrongsGermanOutcome.BadRequest => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status200OK,
    };

    /// <summary>400 invalid key, kind or text; 409 no proposal.</summary>
    public static int StatusOf(StrongsGermanReviewOutcome outcome) => outcome switch
    {
        StrongsGermanReviewOutcome.NoProposal => StatusCodes.Status409Conflict,
        StrongsGermanReviewOutcome.Invalid => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status200OK,
    };
}
