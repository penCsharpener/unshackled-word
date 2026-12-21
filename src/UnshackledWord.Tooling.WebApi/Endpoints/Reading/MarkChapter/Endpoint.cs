using FastEndpoints;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading.MarkChapter;

/// <summary>Marks or unmarks verses of a chapter as read (roadmap 0038.1).</summary>
[RequiresLogin]
public sealed class Endpoint : ReadingEndpoint<MarkChapterReadingRequest, MarkChapterReadingResponse>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("chapter/{bookId}/{chapter}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<MarkChapterReadingResponse>(200).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409));
        Summary(s => s.Summary = "Marks (`read: true`) or unmarks verses. Idempotent; `changed` lists the verses that really changed, for undo. Without `passId` the active read-through is used, marking creates one if there is none. An unknown verse is a 400 and nothing is written; a finished read-through is a 409.");
    }

    public override async Task HandleAsync(MarkChapterReadingRequest req, CancellationToken ct)
    {
        var (status, response) = await _service.MarkAsync(UserId, req, ct);
        await SendStatusAsync(status, response, ct);
    }
}

public sealed class Validator : Validator<MarkChapterReadingRequest>
{
    public Validator()
    {
        Include(new MarkChapterReadingRequestValidator());
    }
}
