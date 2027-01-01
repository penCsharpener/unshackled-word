using System.Security.Claims;
using System.Text;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Shouldly;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.Dashboard;
using Xunit;
using ExportMyBooks = UnshackledWord.Tooling.WebApi.Endpoints.Books.MyBooks.Export.Endpoint;
using ImportMyBooks = UnshackledWord.Tooling.WebApi.Endpoints.Books.MyBooks.Import.Endpoint;
using ImportRequest = UnshackledWord.Tooling.WebApi.Endpoints.Books.MyBooks.Import.ImportMyBooksRequest;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0047.17 and 0047.18: the file of the own data, always for the signed-in user.</summary>
public class MyBooksEndpointTests
{
    private const string Empty = "{\"format\":\"unshackled-word.my-books\",\"formatVersion\":1}";

    private readonly IMyBooksRepository _repository = Substitute.For<IMyBooksRepository>();
    private readonly IReadingRepository _readings = Substitute.For<IReadingRepository>();
    private readonly IActivityRepository _timeZones = Substitute.For<IActivityRepository>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public MyBooksEndpointTests()
    {
        _timeZones.TimeZoneExistsAsync("Europe/Berlin", default).ReturnsForAnyArgs(call => Task.FromResult(call.Arg<string>() == "Europe/Berlin"));
    }

    private static void AsUser(DefaultHttpContext context)
    {
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "5")], "test"));
        context.Response.Body = new MemoryStream();
    }

    private MyBooksService Service() => new(_repository, _readings, _timeZones, TimeProvider.System);

    private static IFormFile FormFile(byte[] content) => new FormFile(new MemoryStream(content), 0, content.Length, "file", "my-books.json");

    private static string Body(DefaultHttpContext context) => Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());

    [Fact]
    public void Every_signed_in_user_may_use_both()
    {
        var export = Factory.Create<ExportMyBooks>(AsUser, Service());
        var import = Factory.Create<ImportMyBooks>(AsUser, Service());

        export.Definition.AllowedRoles.ShouldBeNull();
        import.Definition.AllowedRoles.ShouldBeNull();
        export.Definition.AnonymousVerbs.ShouldBeNull();
        import.Definition.AnonymousVerbs.ShouldBeNull();
    }

    [Fact]
    public async Task The_export_is_a_download_of_the_callers_data()
    {
        _repository.ExportAsync(5, default).ReturnsForAnyArgs(new MyBooksStored([], [], [], []));
        var endpoint = Factory.Create<ExportMyBooks>(AsUser, Service());

        await endpoint.HandleAsync(Ct);

        await _repository.Received().ExportAsync(5, Arg.Any<CancellationToken>());
        var headers = endpoint.HttpContext.Response.Headers;
        headers.CacheControl.ToString().ShouldBe("private, no-store");
        headers.ContentDisposition.ToString().ShouldStartWith("attachment; filename=my-books-");
        Body((DefaultHttpContext)endpoint.HttpContext).ShouldStartWith("{\n  \"format\": \"unshackled-word.my-books\"");
    }

    [Theory]
    [InlineData(null, true, "Europe/Berlin", "preview")]
    [InlineData(Empty, null, "Europe/Berlin", "preview")]
    [InlineData("", true, "Europe/Berlin", "fileFormat")]
    [InlineData("nonsense", true, "Europe/Berlin", "fileFormat")]
    [InlineData(Empty, false, null, "timeZone")]
    [InlineData(Empty, false, "Nowhere/Nothing", "timeZone")]
    public async Task A_refused_request_is_400_with_a_code_and_writes_nothing(string? content, bool? preview, string? timeZone, string code)
    {
        var endpoint = Factory.Create<ImportMyBooks>(AsUser, Service());
        // the first case: no file and no preview
        var request = new ImportRequest
        {
            File = content is null ? null : FormFile(Encoding.UTF8.GetBytes(content)),
            Preview = content is null ? null : preview,
            TimeZone = timeZone,
        };

        await endpoint.HandleAsync(request, Ct);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        Body((DefaultHttpContext)endpoint.HttpContext).ShouldStartWith($"{{\"code\":\"{code}\"");
        _repository.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_over_the_limit_is_refused_before_it_is_read()
    {
        var file = Substitute.For<IFormFile>();
        file.Length.Returns(MyBooksLimits.MaxFileBytes + 1L);
        var endpoint = Factory.Create<ImportMyBooks>(AsUser, Service());

        await endpoint.HandleAsync(new ImportRequest { File = file, Preview = true, TimeZone = "Europe/Berlin" }, Ct);

        Body((DefaultHttpContext)endpoint.HttpContext).ShouldStartWith("{\"code\":\"fileTooLarge\"");
        file.DidNotReceive().OpenReadStream();
    }
}
