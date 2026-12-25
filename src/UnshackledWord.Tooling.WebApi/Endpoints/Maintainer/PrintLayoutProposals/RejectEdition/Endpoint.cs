using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.RejectEdition;

/// <summary>Maintainer rejects a proposed edition (roadmap 0040.12) with a reason its author can read.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<RejectPrintProposalRequest, object>
{
    private readonly PrintProposalService _service;

    public Endpoint(PrintProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("print-layout-proposals/editions/{id}/reject");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        // Without the default request type metadata, so a POST without body and content type is accepted.
        Description(b => b.Produces<PrintLayoutResponse>(200).Produces<PrintLayoutProblem>(400).Produces<PrintLayoutProblem>(404)
            .Produces<PrintLayoutProblem>(409), clearDefaults: true);
        Summary(s =>
        {
            s.Summary = "Maintainer: the proposed edition becomes `rejected`; body optional `{ \"reason\": \"…\" }` (max 500 characters). Its ISBNs "
                        + "are free for other editions and its pending page suggestions are rejected with the same reason.";
            s[400] = "`reason`: too long.";
            s[404] = "`notFound`.";
            s[409] = "`notPending`: the edition is not proposed.";
        });
    }

    public override async Task HandleAsync(RejectPrintProposalRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.RejectEditionAsync(PrintLayoutHttp.Caller(User), req.Id, req.Reason, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
