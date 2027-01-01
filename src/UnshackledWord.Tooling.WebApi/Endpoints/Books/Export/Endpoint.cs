using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Export;

/// <summary>Download of the whole library for another installation (roadmap 0047.15), admins only.</summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<object>
{
    private readonly LibraryTransferService _service;

    public Endpoint(LibraryTransferService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("export");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin);
        Description(b => b.Produces<LibraryFile>(200, "application/json").Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Downloads all books of the library as `library-YYYYMMDD-HHmmss.json` (format `unshackled-word.library`). Admins only.";
            s[409] = "The library is beyond what an import takes: `tooManyBooks` or `fileTooLarge`.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.ExportAsync(AppVersion.Current, ct);
        if (outcome.Response is not { } file)
        {
            await Send.ResponseAsync(outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
            return;
        }

        await Send.BytesAsync(file.Content, file.FileName, "application/json", cancellation: ct);
    }
}
