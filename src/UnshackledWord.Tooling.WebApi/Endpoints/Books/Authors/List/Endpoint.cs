using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Authors.List;

/// <summary>Search of the authors for the dropdown (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<LibraryNameQueryRequest, object>
{
    private readonly AuthorService _service;

    public Endpoint(AuthorService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("authors");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<AuthorListResponse>(200));
        Summary(s => s.Summary = "At most 20 authors matching `query`, each with its number of books.");
    }

    public override async Task HandleAsync(LibraryNameQueryRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync((object)await _service.ListAsync(LibraryHttp.Caller(User), req.Query, ct), ct);
    }
}
