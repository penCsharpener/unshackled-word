using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Publishers.List;

/// <summary>Search of the publishers for the dropdown (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<LibraryNameQueryRequest, object>
{
    private readonly PublisherService _service;

    public Endpoint(PublisherService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("publishers");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<PublisherListResponse>(200));
        Summary(s => s.Summary = "At most 20 publishers matching `query`, each with its number of books.");
    }

    public override async Task HandleAsync(LibraryNameQueryRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync((object)await _service.ListAsync(LibraryHttp.Caller(User), req.Query, ct), ct);
    }
}
