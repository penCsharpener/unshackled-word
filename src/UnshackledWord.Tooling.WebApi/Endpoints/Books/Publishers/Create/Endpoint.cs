using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Publishers.Create;

/// <summary>Adds a publisher; every signed-in user may (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SavePublisherRequest, object>
{
    private readonly PublisherService _service;

    public Endpoint(PublisherService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("publishers");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<PublisherResponse>(201).Produces<LibraryProblem>(400).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Adds a publisher.";
            s[400] = "A field is invalid; `code` names it.";
            s[409] = "`publisherExists`: `existingId` has this name.";
        });
    }

    public override async Task HandleAsync(SavePublisherRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.CreateAsync(LibraryHttp.Caller(User), req, ct);
        var status = outcome.Status == LibraryStatus.Ok ? StatusCodes.Status201Created : LibraryHttp.StatusCode(outcome.Status);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, status, ct);
    }
}
