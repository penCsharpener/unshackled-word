using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books;

public static class LibraryHttp
{
    /// <summary>The caller from the session; never taken from the request. Every library endpoint needs a login, so the id is there.</summary>
    public static LibraryCaller Caller(ClaimsPrincipal user) =>
        new(int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!, System.Globalization.CultureInfo.InvariantCulture), user.HasWriteRole());

    public static int StatusCode(LibraryStatus status) => status switch
    {
        LibraryStatus.Ok => StatusCodes.Status200OK,
        LibraryStatus.Forbidden => StatusCodes.Status403Forbidden,
        LibraryStatus.NotFound => StatusCodes.Status404NotFound,
        LibraryStatus.Conflict => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };
}
