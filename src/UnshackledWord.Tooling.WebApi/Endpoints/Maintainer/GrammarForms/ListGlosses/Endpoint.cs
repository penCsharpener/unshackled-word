using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms.Glosses;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.ListGlosses;

/// <summary>Maintainer: the review list "Formen-Glossen" (roadmap 0037.7f).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListFormGlossesRequest, FormGlossListResponse>
{
    private readonly FormGlossRepository _repository;

    public Endpoint(FormGlossRepository repository) => _repository = repository;

    public override void Configure()
    {
        Get("grammar-forms/glosses");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Page (50 rows) of the form glosses: `lemma` (part of the lemma key), `status` (`proposed` default, `confirmed`, `rejected`, `all`), `page`. Rows carry lemma, code, suffix, decoded German label, example form, gloss, status, source and updatedAt; the response also counts every status for the lemma filter. 400 for an unknown status.");
    }

    public override async Task HandleAsync(ListFormGlossesRequest req, CancellationToken ct)
    {
        var status = string.IsNullOrWhiteSpace(req.Status) ? FormGlossStatus.Proposed : req.Status.Trim().ToLowerInvariant();

        if (status != "all" && status is not (FormGlossStatus.Proposed or FormGlossStatus.Confirmed or FormGlossStatus.Rejected))
        {
            AddError(r => r.Status!, "Unknown status.");
            await Send.ErrorsAsync(StatusCodes.Status400BadRequest, ct);

            return;
        }

        await Send.OkAsync(await _repository.ListAsync(req.Lemma, status == "all" ? null : status, req.Page ?? 1, ct), ct);
    }
}
