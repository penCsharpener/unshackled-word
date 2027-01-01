using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Markdown;

/// <summary>Download of the own notes on one book as a Markdown file (roadmap 0047.14).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<BookNotesMarkdownRequest, object>
{
    private readonly BookNoteDownloadService _service;

    public Endpoint(BookNoteDownloadService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("markdown");
        Group<BookNotesRouteGroupConfig>();
        Description(b => b.Produces<byte[]>(200, "text/markdown").Produces<LibraryProblem>(400).Produces<LibraryProblem>(404));
        Summary(s => s.Summary = "Downloads the own notes on the book `bookId` as `notizen-<title>.md` (`notes-…` with `language=en`).");
    }

    public override async Task HandleAsync(BookNotesMarkdownRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.BuildAsync(LibraryHttp.Caller(User).UserId, req.BookId, req.Language, ct);
        if (outcome.Response is not { } file)
        {
            await Send.ResponseAsync(outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);

            return;
        }

        await Send.BytesAsync(file.Content, file.FileName, "text/markdown; charset=utf-8", cancellation: ct);
    }
}
