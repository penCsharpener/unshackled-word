using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Delete;

/// <summary>Removes an own reading with its entries (roadmap 0047.4).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ReadingIdRequest, object>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("{id:int}");
        Group<ReadingsRouteGroupConfig>();
        Description(b => b.Produces(204).Produces<LibraryProblem>(404));
        Summary(s => s.Summary = "Deletes an own reading and its entries.");
    }

    public override async Task HandleAsync(ReadingIdRequest req, CancellationToken ct)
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
