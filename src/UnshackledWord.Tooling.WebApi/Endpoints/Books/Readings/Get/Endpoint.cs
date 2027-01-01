using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Get;

/// <summary>One own reading (roadmap 0047.4, numbers 0047.6).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<GetReadingRequest, object>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("{id:int}");
        Group<ReadingsRouteGroupConfig>();
        Description(b => b.Produces<ReadingResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404));
        Summary(s => s.Summary = "One own reading with its numbers, entries and next page.");
    }

    public override async Task HandleAsync(GetReadingRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.GetAsync(LibraryHttp.Caller(User).UserId, req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
