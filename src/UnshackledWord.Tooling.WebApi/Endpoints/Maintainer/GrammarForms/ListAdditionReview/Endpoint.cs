using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.ListAdditionReview;

/// <summary>Maintainer: the review list of added forms (roadmap 0037.10), proposals of form-fill runs first of all.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListGrammarFormAdditionReviewRequest, GrammarFormAdditionReviewListResponse>
{
    private readonly GrammarFormAdditionRepository _repository;

    public Endpoint(GrammarFormAdditionRepository repository) => _repository = repository;

    public override void Configure()
    {
        Get("grammar-forms/additions/review");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Page (50 rows) of the added forms: `lemma` (part of the lemma key), `status` (`proposed` default, `confirmed`, `rejected`, `all`), `page`. Rows carry the addition (with status and origin), lemma, decoded German label and `attested` (occurrences of attested rows of the same form; an attested proposal can only be rejected); the response also counts every status for the lemma filter. 400 for an unknown status.");
    }

    public override async Task HandleAsync(ListGrammarFormAdditionReviewRequest req, CancellationToken ct)
    {
        var status = string.IsNullOrWhiteSpace(req.Status) ? GrammarFormAdditionStatus.Proposed : req.Status.Trim().ToLowerInvariant();

        if (status != "all" && status is not (GrammarFormAdditionStatus.Proposed or GrammarFormAdditionStatus.Confirmed or GrammarFormAdditionStatus.Rejected))
        {
            AddError(r => r.Status!, "Unknown status.");
            await Send.ErrorsAsync(StatusCodes.Status400BadRequest, ct);

            return;
        }

        await Send.OkAsync(await _repository.ListReviewAsync(req.Lemma, status == "all" ? null : status, req.Page ?? 1, ct), ct);
    }
}
