using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Create;

/// <summary>Starts reading a book, or marks it as read (roadmap 0047.4).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<CreateReadingRequest, object>
{
    private readonly ReadingService _service;

    public Endpoint(ReadingService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("");
        Group<ReadingsRouteGroupConfig>();
        Description(b => b.Produces<ReadingResponse>(201).Produces<LibraryProblem>(400).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Starts a reading; `state` finished marks a book as read that was never started.";
            s[400] = "A field is invalid; `code` names it.";
            s[409] = "`openReadingExists`: the open reading of the book is `existingId`.";
        });
    }

    public override async Task HandleAsync(CreateReadingRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.CreateAsync(LibraryHttp.Caller(User).UserId, req, ct);
        var status = outcome.Status == LibraryStatus.Ok ? StatusCodes.Status201Created : LibraryHttp.StatusCode(outcome.Status);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, status, ct);
    }
}
