using FastEndpoints;
using Microsoft.Net.Http.Headers;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Columns;

/// <summary>The start of every column of a printed edition, recorded or estimated (roadmap 0040.9).</summary>
public sealed class Endpoint : Endpoint<PrintLayoutIdRequest, object>
{
    private readonly PrintLayoutColumnsService _service;

    public Endpoint(PrintLayoutColumnsService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("printLayouts/{id}/columns");
        Description(b => b.Produces<PrintLayoutColumnsResponse>(200).Produces<PrintLayoutProblem>(404));
        Summary(s => s.Summary = "Page, column and first word of every column; `estimated` marks computed ones, `check` recorded ones to look at. 404 (`notFound`) if the edition does not exist or the caller may not see it.");
    }

    public override async Task HandleAsync(PrintLayoutIdRequest req, CancellationToken ct)
    {
        var outcome = await _service.GetAsync(req.Id, PrintLayoutHttp.Caller(User), ct);
        if (outcome.Answer is not { } answer)
        {
            HttpContext.Response.Headers.CacheControl = "private, no-store";
            var problem = new PrintLayoutProblem { Code = PrintLayoutErrorCodes.NotFound, Message = "The edition does not exist." };
            await Send.ResponseAsync(problem, StatusCodes.Status404NotFound, ct);
            return;
        }

        // Revalidated each time against a hash of the content, like bookText. Weak, since the bytes differ per encoding.
        var etag = new EntityTagHeaderValue($"\"{answer.Hash}\"", isWeak: true);
        HttpContext.Response.Headers.CacheControl = outcome.IsPublic ? "public, no-cache" : "private, no-cache";
        HttpContext.Response.Headers.ETag = etag.ToString();

        if (HttpContext.Request.GetTypedHeaders().IfNoneMatch.Any(x => x.Compare(etag, useStrongComparison: false)))
        {
            await Send.ResultAsync(TypedResults.StatusCode(StatusCodes.Status304NotModified));
            return;
        }

        await Send.OkAsync(answer.Response, ct);
    }
}
