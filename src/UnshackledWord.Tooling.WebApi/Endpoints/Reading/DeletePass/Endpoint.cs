using FastEndpoints;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading.DeletePass;

/// <summary>Deletes a read-through with all its ticks (roadmap 0038.4).</summary>
[RequiresLogin]
public sealed class Endpoint : ReadingEndpoint<DeleteReadingPassRequest, EmptyResponse>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("passes/{id}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces(204).ProducesProblem(404));
        Summary(s => s.Summary = "Deletes the own read-through `id` with all its ticks. 204 on success; somebody else's is a 404.");
    }

    public override async Task HandleAsync(DeleteReadingPassRequest req, CancellationToken ct)
    {
        if (await _service.DeletePassAsync(UserId, req.Id, ct))
        {
            NoStore();
            await Send.NoContentAsync(ct);

            return;
        }

        await SendStatusAsync(ReadingStatus.PassNotFound, null, ct);
    }
}

public sealed class Validator : Validator<DeleteReadingPassRequest>
{
    public Validator()
    {
        Include(new DeleteReadingPassRequestValidator());
    }
}
