using FastEndpoints;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Create;

/// <summary>Creates a printed edition (roadmap 0040.8): active for a maintainer, otherwise proposed.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SavePrintLayoutRequest, object>
{
    private readonly PrintLayoutService _service;

    public Endpoint(PrintLayoutService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("printLayouts");
        Description(b => b.Produces<PrintLayoutResponse>(201).Produces<PrintLayoutProblem>(400).Produces<PrintLayoutProblem>(409));
        Summary(s =>
        {
            s.Summary = "Logged-in user: creates a printed edition, `active` for a maintainer, otherwise `proposed`. `isbns` are ISBN-10 or ISBN-13 (hyphens "
                        + "and spaces allowed), stored as 13 digits.";
            s[400] = "A field or ISBN is invalid; `code` names it.";
            s[409] = "`isbnInUse`: an ISBN belongs to another edition. `tooManyProposedLayouts`: 10 proposed editions of the caller wait already.";
        });
    }

    public override async Task HandleAsync(SavePrintLayoutRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.CreateAsync(PrintLayoutHttp.Caller(User), req, ct);
        var status = outcome.Status == PrintLayoutStatus.Ok ? StatusCodes.Status201Created : PrintLayoutHttp.StatusCode(outcome.Status);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, status, ct);
    }
}
