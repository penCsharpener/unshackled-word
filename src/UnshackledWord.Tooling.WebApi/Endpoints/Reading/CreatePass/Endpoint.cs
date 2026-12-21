using FastEndpoints;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading.CreatePass;

/// <summary>Starts a new read-through and makes it the active one (roadmap 0038.4).</summary>
[RequiresLogin]
public sealed class Endpoint : ReadingEndpoint<CreateReadingPassRequest, ReadingPassResponse>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("passes");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ReadingPassResponse>(201).ProducesProblem(400));
        Summary(s => s.Summary = "Creates a read-through named `name` (at most 80 characters) and makes it the only active one; it starts empty. Answers 201 with the read-through.");
    }

    public override async Task HandleAsync(CreateReadingPassRequest req, CancellationToken ct)
    {
        NoStore();
        await Send.ResponseAsync(await _service.CreatePassAsync(UserId, req, ct), StatusCodes.Status201Created, ct);
    }
}

public sealed class Validator : Validator<CreateReadingPassRequest>
{
    public Validator()
    {
        Include(new CreateReadingPassRequestValidator());
    }
}
