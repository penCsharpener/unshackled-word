using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Update;

/// <summary>Page range, due date and state of an own reading (roadmap 0047.4).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<UpdateReadingRequest, object>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("{id:int}");
        Group<ReadingsRouteGroupConfig>();
        Description(b => b.Produces<ReadingResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Changes range and due date; marks as read, gives up or reopens.";
            s[409] = "`openReadingExists` on reopening, or `readingClosed`: the range changes only while open.";
        });
    }

    public override async Task HandleAsync(UpdateReadingRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.UpdateAsync(LibraryHttp.Caller(User).UserId, req.Id, req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
