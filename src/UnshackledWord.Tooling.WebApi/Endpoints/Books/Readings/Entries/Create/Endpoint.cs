using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Entries.Create;

/// <summary>Records a page range (roadmap 0047.5).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ReadingEntryRequest, object>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("{id:int}/entries");
        Group<ReadingsRouteGroupConfig>();
        Description(b => b.Produces<ReadingResponse>(201).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Records pages read in an own open reading; answers with the reading and its new numbers.";
            s[400] = "A field is invalid; `code` is `pages`, `readOn` or `timeZone`.";
            s[409] = "`readingClosed`: pages change only while the reading is open.";
        });
    }

    public override async Task HandleAsync(ReadingEntryRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.AddEntryAsync(LibraryHttp.Caller(User).UserId, req, ct);
        var status = outcome.Status == LibraryStatus.Ok ? StatusCodes.Status201Created : LibraryHttp.StatusCode(outcome.Status);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, status, ct);
    }
}
