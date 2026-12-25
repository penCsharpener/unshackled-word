using FastEndpoints;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Delete;

/// <summary>Deletes a printed edition with its pages (roadmap 0040.8): maintainers, and the author while it is proposed.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<PrintLayoutIdRequest, object>
{
    private readonly PrintLayoutService _service;

    public Endpoint(PrintLayoutService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("printLayouts/{id}");
        Description(b => b.Produces(204).Produces<PrintLayoutProblem>(403).Produces<PrintLayoutProblem>(404));
        Summary(s =>
        {
            s.Summary = "Maintainer, or the author while it is `proposed`: deletes the edition with its ISBNs, pages and suggestions. 204.";
            s[403] = "`notAllowed`.";
        });
    }

    public override async Task HandleAsync(PrintLayoutIdRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.DeleteAsync(req.Id, PrintLayoutHttp.Caller(User), ct);
        if (outcome.Status == PrintLayoutStatus.Ok)
        {
            await Send.NoContentAsync(ct);
            return;
        }

        await Send.ResponseAsync(outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
