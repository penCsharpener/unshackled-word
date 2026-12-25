using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Proposals.Mine;

/// <summary>The caller's own page suggestions (roadmap 0040.12), all states, so the editor can show a rejection reason.</summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<MyPrintProposalsResponse>
{
    private readonly PrintProposalService _service;

    public Endpoint(PrintProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("printLayouts/proposals/mine");
        Summary(s => s.Summary = "Logged-in user: own page suggestions, newest first (at most 200), with `state` (pending, accepted, rejected, "
                                 + "superseded), `content`, `createdAt`, `decidedAt` and the rejection `reason`.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await Send.OkAsync(await _service.ListMineAsync(userId, ct), ct);
    }
}
