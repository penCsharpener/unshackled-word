using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Entries.Update;

/// <summary>Replaces a recorded page range (roadmap 0047.5).</summary>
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
        Put("{id:int}/entries/{entryId:int}");
        Group<ReadingsRouteGroupConfig>();
        Description(b => b.Produces<ReadingResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Replaces an entry of an own open reading; answers with the reading and its new numbers.";
            s[400] = "A field is invalid; `code` is `pages`, `readOn` or `timeZone`.";
            s[409] = "`readingClosed`: pages change only while the reading is open.";
        });
    }

    public override async Task HandleAsync(ReadingEntryRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.UpdateEntryAsync(LibraryHttp.Caller(User).UserId, req, ct);
        var status = LibraryHttp.StatusCode(outcome.Status);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, status, ct);
    }
}
