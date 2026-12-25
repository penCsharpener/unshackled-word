using System.Security.Claims;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts;

public static class PrintLayoutHttp
{
    /// <summary>The caller from the session; never taken from the request.</summary>
    public static PrintLayoutCaller Caller(ClaimsPrincipal user) =>
        new(int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null, user.HasWriteRole());

    public static int StatusCode(PrintLayoutStatus status) => status switch
    {
        PrintLayoutStatus.Ok => StatusCodes.Status200OK,
        PrintLayoutStatus.Forbidden => StatusCodes.Status403Forbidden,
        PrintLayoutStatus.NotFound => StatusCodes.Status404NotFound,
        PrintLayoutStatus.Conflict => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };
}
