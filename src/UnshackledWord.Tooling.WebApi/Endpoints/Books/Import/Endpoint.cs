using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Import;

public sealed class ImportLibraryRequest
{
    public IFormFile? File { get; set; }

    /// <summary>In the query string: true decides everything and writes nothing.</summary>
    [QueryParam]
    public bool Preview { get; set; }
}

/// <summary>Adds the books of a library file that are not here yet (roadmap 0047.16), admins only.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ImportLibraryRequest, object>
{
    private readonly LibraryTransferService _service;

    public Endpoint(LibraryTransferService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("import");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin);
        AllowFileUploads();
        Description(b => b.Produces<LibraryImportResponse>(200).Produces<LibraryProblem>(400));
        Summary(s =>
        {
            s.Summary = "Imports a library file (multipart field `file`, at most 10 MB and 5,000 books); `preview=true` writes nothing. Admins only.";
            s[400] = "The whole file is refused: `fileTooLarge`, `fileFormat`, `fileVersion` or `tooManyBooks`.";
        });
    }

    public override async Task HandleAsync(ImportLibraryRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await ImportAsync(req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }

    private async Task<LibraryOutcome<LibraryImportResponse>> ImportAsync(ImportLibraryRequest req, CancellationToken ct)
    {
        if (req.File is null) return LibraryOutcome<LibraryImportResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.FileFormat);

        // before the file is read into memory
        if (req.File.Length > LibraryTransferService.MaxFileBytes)
        {
            return LibraryOutcome<LibraryImportResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.FileTooLarge);
        }

        using var buffer = new MemoryStream((int)req.File.Length);
        await using (var stream = req.File.OpenReadStream())
        {
            await stream.CopyToAsync(buffer, ct);
        }

        return await _service.ImportAsync(LibraryHttp.Caller(User).UserId, buffer.GetBuffer().AsMemory(0, (int)buffer.Length), req.Preview, ct);
    }
}
