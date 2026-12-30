using FastEndpoints;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading.MarkBook;

/// <summary>Marks or unmarks a whole book or chapter as read.</summary>
[RequiresLogin]
public sealed class Endpoint : ReadingEndpoint<MarkBookReadingRequest, MarkBookReadingResponse>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("book/{bookId}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<MarkBookReadingResponse>(200).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409));
        Summary(s => s.Summary = "Marks (`read: true`) or unmarks all verses of a book, or of one `chapter` of it. Idempotent. Without `passId` the active read-through is used, marking creates one if there is none. A finished read-through is a 409.");
    }

    public override async Task HandleAsync(MarkBookReadingRequest req, CancellationToken ct)
    {
        var (status, response) = await _service.MarkBookAsync(UserId, req, ct);
        await SendStatusAsync(status, response, ct);
    }
}

public sealed class Validator : Validator<MarkBookReadingRequest>
{
    public Validator()
    {
        Include(new MarkBookReadingRequestValidator());
    }
}
