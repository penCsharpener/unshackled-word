using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Update;

/// <summary>Replaces an own note (roadmap 0047.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<UpdateBookNoteRequest, object>
{
    private readonly BookNoteService _service;

    public Endpoint(BookNoteService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("{id:guid}");
        Group<BookNotesRouteGroupConfig>();
        Description(b => b.Produces<BookNoteResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Replaces reference and text of an own note.";
            s[409] = "`noteChanged`: the stored note no longer has the `updatedAt` of the request.";
        });
    }

    public override async Task HandleAsync(UpdateBookNoteRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.UpdateAsync(LibraryHttp.Caller(User).UserId, req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
