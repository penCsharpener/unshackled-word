using UnshackledWord.Application.Features.Composition.Review;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview;

public static class CompositionReviewHttp
{
    /// <summary>404 unknown key, 409 no proposal or a human set in the way, 400 a rule or the cycle check fails.</summary>
    public static int StatusOf(CompositionReviewOutcome outcome) => outcome switch
    {
        CompositionReviewOutcome.NotFound => StatusCodes.Status404NotFound,
        CompositionReviewOutcome.NoProposal => StatusCodes.Status409Conflict,
        CompositionReviewOutcome.HumanProtected => StatusCodes.Status409Conflict,
        CompositionReviewOutcome.Cycle => StatusCodes.Status400BadRequest,
        CompositionReviewOutcome.Invalid => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status200OK,
    };
}
