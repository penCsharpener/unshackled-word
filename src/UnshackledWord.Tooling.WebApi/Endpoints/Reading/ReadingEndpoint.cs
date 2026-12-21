using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Reading;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading;

/// <summary>Base of the reading progress endpoints (roadmap 0038): signed-in user, no caching, outcome-to-HTTP mapping (404, 409, 400).</summary>
public abstract class ReadingEndpoint<TRequest, TResponse> : Endpoint<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : class
{
    /// <summary>The signed-in user from the session; never taken from the request.</summary>
    protected int UserId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id
        : throw new InvalidOperationException("The endpoint requires a signed-in user.");

    protected void NoStore() => HttpContext.Response.Headers.CacheControl = "private, no-store";

    protected async Task SendStatusAsync(ReadingStatus status, TResponse? response, CancellationToken ct)
    {
        NoStore();
        if (status == ReadingStatus.Ok)
        {
            await Send.OkAsync(response!, ct);

            return;
        }

        var (code, message) = status switch
        {
            ReadingStatus.PassNotFound => (StatusCodes.Status404NotFound, "The read-through does not exist."),
            ReadingStatus.PassFinished => (StatusCodes.Status409Conflict, "The read-through is finished."),
            _ => (StatusCodes.Status400BadRequest, "At least one verse does not exist in this chapter."),
        };
        AddError(message);
        await Send.ErrorsAsync(code, ct);
    }
}
