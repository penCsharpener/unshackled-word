using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Publishers.Update;

/// <summary>Changes a publisher: its creator and maintainers (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<UpdatePublisherRequest, object>
{
    private readonly PublisherService _service;

    public Endpoint(PublisherService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("publishers/{id:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<PublisherResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(403).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Renames a publisher.";
            s[400] = "A field is invalid; `code` names it.";
            s[403] = "`notAllowed`.";
            s[409] = "`publisherExists`: `existingId` has this name.";
        });
    }

    public override async Task HandleAsync(UpdatePublisherRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.UpdateAsync(LibraryHttp.Caller(User), req.Id, req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
