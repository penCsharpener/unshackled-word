using FastEndpoints;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Update;

/// <summary>Changes a printed edition (roadmap 0040.8): maintainers, and the author while it is proposed.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<UpdatePrintLayoutRequest, object>
{
    private readonly PrintLayoutService _service;

    public Endpoint(PrintLayoutService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("printLayouts/{id}");
        Description(b => b.Produces<PrintLayoutResponse>(200).Produces<PrintLayoutProblem>(400).Produces<PrintLayoutProblem>(403)
            .Produces<PrintLayoutProblem>(404).Produces<PrintLayoutProblem>(409));
        Summary(s =>
        {
            s.Summary = "Maintainer, or the author while it is `proposed`: replaces all fields and ISBNs of the edition. The state stays.";
            s[400] = "A field or ISBN is invalid; `code` names it.";
            s[403] = "`notAllowed`.";
            s[409] = "`isbnInUse`: an ISBN belongs to another edition.";
        });
    }

    public override async Task HandleAsync(UpdatePrintLayoutRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.UpdateAsync(req.Id, PrintLayoutHttp.Caller(User), req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
