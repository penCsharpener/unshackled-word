using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.AcceptEdition;

/// <summary>Maintainer accepts a proposed edition (roadmap 0040.12): it becomes active.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<PrintLayoutIdRequest, object>
{
    private readonly PrintProposalService _service;

    public Endpoint(PrintProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("print-layout-proposals/editions/{id}/accept");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        // Without the default request type metadata, so a POST without body and content type is accepted.
        Description(b => b.Produces<PrintLayoutResponse>(200).Produces<PrintLayoutProblem>(404)
            .Produces<PrintLayoutProblem>(409), clearDefaults: true);
        Summary(s =>
        {
            s.Summary = "Maintainer: the proposed edition with this id becomes `active`.";
            s[404] = "`notFound`.";
            s[409] = "`notPending`: the edition is not proposed.";
        });
    }

    public override async Task HandleAsync(PrintLayoutIdRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.AcceptEditionAsync(PrintLayoutHttp.Caller(User), req.Id, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
