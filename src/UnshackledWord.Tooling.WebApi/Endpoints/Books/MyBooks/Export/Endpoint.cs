using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.MyBooks.Export;

/// <summary>Download of the caller's own readings, goals and notes (roadmap 0047.17).</summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<object>
{
    private readonly MyBooksService _service;

    public Endpoint(MyBooksService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("export");
        Group<MyBooksRouteGroupConfig>();
        Description(b => b.Produces<MyBooksFile>(200, "application/json").Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Downloads the own readings, goals and notes as `my-books-YYYYMMDD-HHmmss.json` (format `unshackled-word.my-books`).";
            s[409] = "The data is beyond what an import takes: `tooManyBooks`, `tooManyReadings`, `tooManyEntries`, `tooManyGoals`, "
                     + "`tooManyNotes` or `fileTooLarge`.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.ExportAsync(LibraryHttp.Caller(User).UserId, AppVersion.Current, ct);
        if (outcome.Response is not { } file)
        {
            await Send.ResponseAsync(outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
            return;
        }

        await Send.BytesAsync(file.Content, file.FileName, "application/json", cancellation: ct);
    }
}
