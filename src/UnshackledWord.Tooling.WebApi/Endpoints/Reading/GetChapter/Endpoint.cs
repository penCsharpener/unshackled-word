using FastEndpoints;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading.GetChapter;

/// <summary>The read verses of a chapter in the signed-in user's read-through (roadmap 0038.1).</summary>
[RequiresLogin]
public sealed class Endpoint : ReadingEndpoint<GetChapterReadingRequest, ChapterReadingResponse>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("chapter/{bookId}/{chapter}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ChapterReadingResponse>(200).ProducesProblem(400).ProducesProblem(404));
        Summary(s => s.Summary = "Read verse numbers of a chapter in the active read-through, or in the own one given by `passId`. Without an active read-through `passId` is missing and `verses` is empty.");
    }

    public override async Task HandleAsync(GetChapterReadingRequest req, CancellationToken ct)
    {
        var response = await _service.GetChapterAsync(UserId, req, ct);
        await SendStatusAsync(response is null ? ReadingStatus.PassNotFound : ReadingStatus.Ok, response, ct);
    }
}

public sealed class Validator : Validator<GetChapterReadingRequest>
{
    public Validator()
    {
        Include(new GetChapterReadingRequestValidator());
    }
}
