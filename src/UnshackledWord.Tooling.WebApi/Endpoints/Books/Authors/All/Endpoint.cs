using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Authors.All;

/// <summary>All authors in pages, for the maintainer page (roadmap 0047.9).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<LibraryPageRequest, object>
{
    private readonly AuthorService _service;

    public Endpoint(AuthorService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("authors/all");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<AuthorPageResponse>(200));
        Summary(s => s.Summary = "Authors matching `query`, 50 per page, each with its number of books.");
    }

    public override async Task HandleAsync(LibraryPageRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync((object)await _service.PageAsync(LibraryHttp.Caller(User), req.Query, req.Page, ct), ct);
    }
}
