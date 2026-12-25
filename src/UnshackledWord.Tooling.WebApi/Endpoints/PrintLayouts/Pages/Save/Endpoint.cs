using FastEndpoints;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Pages.Save;

/// <summary>Replaces what is recorded for one page (roadmap 0040.10, 0040.11); maintainers only until 0040.12.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SavePrintPageRequest, object>
{
    private readonly PrintPageService _service;

    public Endpoint(PrintPageService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("printLayouts/{id}/pages/{page}");
        Description(b => b.Produces<PrintPageResponse>(200).Produces<PrintLayoutProblem>(400).Produces<PrintLayoutProblem>(403)
            .Produces<PrintLayoutProblem>(404).Produces<PrintLayoutProblem>(409));
        Summary(s =>
        {
            s.Summary = "Maintainer: replaces column starts, paragraphs and line count of the page, and optionally the start of the next page. "
                        + "Send `updatedAt` as loaded.";
            s[400] = "`pageOutOfRange`, `column`, `unknownWord`, `columnOrder`, `firstColumn`, `lineCount`, `emptyLines`, `breakDuplicate`, `breakOutsidePage`.";
            s[403] = "`notAllowed`.";
            s[409] = "`stale`: the page changed in the meantime; `current` is its state now.";
        });
    }

    public override async Task HandleAsync(SavePrintPageRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.SaveAsync(req.Id, req.Page, PrintLayoutHttp.Caller(User), req.UpdatedAt, req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
