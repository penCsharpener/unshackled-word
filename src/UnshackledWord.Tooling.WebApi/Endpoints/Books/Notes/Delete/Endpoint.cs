using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Delete;

/// <summary>Removes an own note (roadmap 0047.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<BookNoteIdRequest, object>
{
    private readonly BookNoteService _service;

    public Endpoint(BookNoteService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("{id:guid}");
        Group<BookNotesRouteGroupConfig>();
        Description(b => b.Produces(204).Produces<LibraryProblem>(404));
        Summary(s => s.Summary = "Deletes an own note.");
    }

    public override async Task HandleAsync(BookNoteIdRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.DeleteAsync(LibraryHttp.Caller(User).UserId, req.Id, ct);
        if (outcome.Status == LibraryStatus.Ok)
        {
            await Send.NoContentAsync(ct);
            return;
        }

        await Send.ResponseAsync(outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
