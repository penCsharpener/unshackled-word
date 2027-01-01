using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.MyBooks.Import;

public sealed class ImportMyBooksRequest
{
    public IFormFile? File { get; set; }

    /// <summary>In the query string, required: true decides everything and writes nothing.</summary>
    [QueryParam]
    public bool? Preview { get; set; }

    /// <summary>In the query string: IANA name, for "not in the future".</summary>
    [QueryParam]
    public string? TimeZone { get; set; }
}

/// <summary>Adds what a file of own data holds to the caller's readings, goals and notes (roadmap 0047.18).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ImportMyBooksRequest, object>
{
    private readonly MyBooksService _service;

    public Endpoint(MyBooksService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("import");
        Group<MyBooksRouteGroupConfig>();
        AllowFileUploads();
        Description(b => b.Produces<MyBooksImportResponse>(200).Produces<LibraryProblem>(400));
        Summary(s =>
        {
            s.Summary = "Imports a file of own data (multipart field `file`, at most 20 MB) for the caller; `preview=true` writes nothing, "
                        + "`preview=false` imports.";
            s[400] = "`preview` or `timeZone` is missing or wrong, or the whole file is refused: `fileTooLarge`, `fileFormat`, `fileVersion`, "
                     + "`tooManyBooks`, `tooManyReadings`, `tooManyEntries`, `tooManyGoals`, `tooManyNotes` or `tooManyNewBooks`.";
        });
    }

    public override async Task HandleAsync(ImportMyBooksRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await ImportAsync(req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }

    private async Task<LibraryOutcome<MyBooksImportResponse>> ImportAsync(ImportMyBooksRequest req, CancellationToken ct)
    {
        // without it a forgotten parameter would write
        if (req.Preview is not { } preview) return Refused(LibraryErrorCodes.Preview);
        if (req.File is null) return Refused(LibraryErrorCodes.FileFormat);

        // before the file is read into memory
        if (req.File.Length > MyBooksLimits.MaxFileBytes) return Refused(LibraryErrorCodes.FileTooLarge);

        using var buffer = new MemoryStream((int)req.File.Length);
        await using (var stream = req.File.OpenReadStream())
        {
            await stream.CopyToAsync(buffer, ct);
        }

        return await _service.ImportAsync(LibraryHttp.Caller(User).UserId, buffer.GetBuffer().AsMemory(0, (int)buffer.Length), preview,
            req.TimeZone, ct);
    }

    private static LibraryOutcome<MyBooksImportResponse> Refused(string code) =>
        LibraryOutcome<MyBooksImportResponse>.Refused(LibraryStatus.Invalid, code);
}
