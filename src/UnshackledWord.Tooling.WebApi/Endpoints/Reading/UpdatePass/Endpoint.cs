using FastEndpoints;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading.UpdatePass;

/// <summary>Renames, activates, finishes or reopens a read-through (roadmap 0038.4).</summary>
[RequiresLogin]
public sealed class Endpoint : ReadingEndpoint<UpdateReadingPassRequest, ReadingPassResponse>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Patch("passes/{id}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ReadingPassResponse>(200).ProducesProblem(400).ProducesProblem(404));
        Summary(s => s.Summary = "`name?`, `active?`, `finished?`. `active: true` makes it the only active one and reopens a finished one; `finished: true` finishes and deactivates it; `finished: false` reopens it without activating. Somebody else's read-through is a 404.");
    }

    public override async Task HandleAsync(UpdateReadingPassRequest req, CancellationToken ct)
    {
        var response = await _service.UpdatePassAsync(UserId, req, ct);
        await SendStatusAsync(response is null ? ReadingStatus.PassNotFound : ReadingStatus.Ok, response, ct);
    }
}

public sealed class Validator : Validator<UpdateReadingPassRequest>
{
    public Validator()
    {
        Include(new UpdateReadingPassRequestValidator());
    }
}
