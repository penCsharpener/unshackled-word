using FastEndpoints;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading.GetOverview;

/// <summary>Read and total verses per book and chapter of one read-through (roadmap 0038.3).</summary>
[RequiresLogin]
public sealed class Endpoint : ReadingEndpoint<GetReadingOverviewRequest, ReadingOverviewResponse>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("passes/{id}/overview");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ReadingOverviewResponse>(200).ProducesProblem(404));
        Summary(s => s.Summary = "Per book and chapter: read and total verses of the own read-through `id`. Totals come from the stored Elb1871 verses. Somebody else's read-through is a 404.");
    }

    public override async Task HandleAsync(GetReadingOverviewRequest req, CancellationToken ct)
    {
        var response = await _service.GetOverviewAsync(UserId, req.Id, ct);
        await SendStatusAsync(response is null ? ReadingStatus.PassNotFound : ReadingStatus.Ok, response, ct);
    }
}

public sealed class Validator : Validator<GetReadingOverviewRequest>
{
    public Validator()
    {
        Include(new GetReadingOverviewRequestValidator());
    }
}
