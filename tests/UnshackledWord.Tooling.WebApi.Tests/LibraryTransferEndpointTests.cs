using System.Security.Claims;
using System.Text;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Shouldly;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using Xunit;
using ExportLibrary = UnshackledWord.Tooling.WebApi.Endpoints.Books.Export.Endpoint;
using ImportLibrary = UnshackledWord.Tooling.WebApi.Endpoints.Books.Import.Endpoint;
using ImportRequest = UnshackledWord.Tooling.WebApi.Endpoints.Books.Import.ImportLibraryRequest;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0047.15 and 0047.16: export and import of the library are for admins only, not for maintainers.</summary>
public class LibraryTransferEndpointTests
{
    private readonly ILibraryTransferRepository _repository = Substitute.For<ILibraryTransferRepository>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void AsAdmin(DefaultHttpContext context)
    {
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "5"), new Claim(ClaimTypes.Role, AppRoles.Admin)], "test", ClaimTypes.Name, ClaimTypes.Role));
        context.Response.Body = new MemoryStream();
    }

    private LibraryTransferService Service() => new(_repository, TimeProvider.System);

    private static IFormFile FormFile(byte[] content) => new FormFile(new MemoryStream(content), 0, content.Length, "file", "library.json");

    [Fact]
    public void Only_admins_export_and_import()
    {
        var export = Factory.Create<ExportLibrary>(AsAdmin, Service());
        var import = Factory.Create<ImportLibrary>(AsAdmin, Service());

        export.Definition.AllowedRoles.ShouldBe([AppRoles.Admin]);
        import.Definition.AllowedRoles.ShouldBe([AppRoles.Admin]);
    }

    [Fact]
    public async Task The_export_is_a_download_that_is_not_cached()
    {
        _repository.ExportBooksAsync(default).ReturnsForAnyArgs([]);
        var endpoint = Factory.Create<ExportLibrary>(AsAdmin, Service());

        await endpoint.HandleAsync(Ct);

        var headers = endpoint.HttpContext.Response.Headers;
        headers.CacheControl.ToString().ShouldBe("private, no-store");
        headers.ContentDisposition.ToString().ShouldStartWith("attachment; filename=library-");
        endpoint.HttpContext.Response.ContentType.ShouldBe("application/json");
    }

    [Theory]
    [InlineData(null, "fileFormat")]
    [InlineData(LibraryTransferService.MaxFileBytes + 1, "fileTooLarge")]
    [InlineData(3, "fileFormat")]
    public async Task A_refused_file_is_400_with_a_code(int? length, string code)
    {
        var endpoint = Factory.Create<ImportLibrary>(AsAdmin, Service());

        await endpoint.HandleAsync(new ImportRequest { Preview = true, File = length is { } l ? FormFile(new byte[l]) : null }, Ct);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        Encoding.UTF8.GetString(((MemoryStream)endpoint.HttpContext.Response.Body).ToArray()).ShouldStartWith($"{{\"code\":\"{code}\"");
    }

    [Fact]
    public async Task Without_preview_nothing_is_read_or_written()
    {
        var endpoint = Factory.Create<ImportLibrary>(AsAdmin, Service());
        var file = "{\"format\":\"unshackled-word.library\",\"formatVersion\":1,\"books\":[]}"u8.ToArray();

        await endpoint.HandleAsync(new ImportRequest { File = FormFile(file) }, Ct);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        Encoding.UTF8.GetString(((MemoryStream)endpoint.HttpContext.Response.Body).ToArray()).ShouldStartWith("{\"code\":\"preview\"");
        _repository.ReceivedCalls().ShouldBeEmpty();
    }
}
