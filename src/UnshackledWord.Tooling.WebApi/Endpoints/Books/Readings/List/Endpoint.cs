using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.List;

/// <summary>The own readings (roadmap 0047.4).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListReadingsRequest, object>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("");
        Group<ReadingsRouteGroupConfig>();
        Description(b => b.Produces<ReadingListResponse>(200).Produces<LibraryProblem>(400));
        Summary(s => s.Summary = "Own readings: open ones by latest activity, then closed ones, newest first.");
    }

    public override async Task HandleAsync(ListReadingsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.ListAsync(LibraryHttp.Caller(User).UserId, req.State, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
