using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Publishers.Delete;

/// <summary>Deletes an unused publisher: its creator and maintainers (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<LibraryIdRequest, object>
{
    private readonly PublisherService _service;

    public Endpoint(PublisherService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("publishers/{id:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces(204).Produces<LibraryProblem>(403).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Deletes a publisher.";
            s[403] = "`notAllowed`.";
            s[409] = "`inUse`: a book names the publisher.";
        });
    }

    public override async Task HandleAsync(LibraryIdRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.DeleteAsync(LibraryHttp.Caller(User), req.Id, ct);
        if (outcome.Status == LibraryStatus.Ok)
        {
            await Send.NoContentAsync(ct);
            return;
        }

        await Send.ResponseAsync(outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
