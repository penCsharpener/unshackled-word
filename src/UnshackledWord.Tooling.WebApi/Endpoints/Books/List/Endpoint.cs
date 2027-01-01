using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.List;

/// <summary>Search of the shared library (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListBooksRequest, object>
{
    private readonly BookService _service;

    public Endpoint(BookService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("books");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<BookListResponse>(200));
        Summary(s => s.Summary = "Books by title, 50 per page with the total; `query` searches title, subtitle, author, publisher and ISBN.");
    }

    public override async Task HandleAsync(ListBooksRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync((object)await _service.ListAsync(LibraryHttp.Caller(User), req.Query, req.Page, ct), ct);
    }
}
