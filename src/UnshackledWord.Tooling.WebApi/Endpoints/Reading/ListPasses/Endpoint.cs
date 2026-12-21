using FastEndpoints;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading.ListPasses;

/// <summary>The signed-in user's read-throughs with progress (roadmap 0038.3).</summary>
[RequiresLogin]
public sealed class Endpoint : ReadingEndpoint<EmptyRequest, ListReadingPassesResponse>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("passes");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ListReadingPassesResponse>(200));
        Summary(s => s.Summary = "Own read-throughs, oldest first: id, name, isActive, startedAt, finishedAt, readVerses and totalVerses (always the verses of Elb1871).");
    }

    public override async Task HandleAsync(EmptyRequest req, CancellationToken ct)
    {
        NoStore();
        await Send.OkAsync(await _service.ListPassesAsync(UserId, ct), ct);
    }
}
