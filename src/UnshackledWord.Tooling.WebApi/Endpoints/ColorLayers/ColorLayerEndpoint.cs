using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers;

/// <summary>Base of the colour layer endpoints (roadmap 0044): who asks, and the answers of a refused write (400, 403, 404, 409).</summary>
public abstract class ColorLayerEndpoint<TRequest, TResponse> : Endpoint<TRequest, TResponse>
    where TRequest : notnull
{
    /// <summary>The caller from the session, never from the request.</summary>
    protected ColorLayerViewer Viewer =>
        new(int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null, User.HasWriteRole());

    /// <summary>For endpoints marked [RequiresLogin].</summary>
    protected int UserId => Viewer.UserId ?? throw new InvalidOperationException("The endpoint requires a signed-in user.");

    /// <summary>What the caller may see depends on the session, so no answer is stored.</summary>
    protected void NoStore() => HttpContext.Response.Headers.CacheControl = "private, no-store";

    protected async Task SendRefusalAsync(ColorWriteResult result, CancellationToken ct)
    {
        if (result is { Status: ColorWriteStatus.InUse, Usage: { } usage })
        {
            await Send.ResultAsync(Results.Json(new ColorStyleInUseResponse { SpanCount = usage.SpanCount, BulkTagCount = usage.BulkTagCount },
                statusCode: StatusCodes.Status409Conflict));

            return;
        }

        var (status, message) = result.Status switch
        {
            ColorWriteStatus.NotFound => (StatusCodes.Status404NotFound, "No such layer or style."),
            ColorWriteStatus.Forbidden => (StatusCodes.Status403Forbidden, "Only the creator may change a layer."),
            ColorWriteStatus.LimitReached => (StatusCodes.Status400BadRequest,
                $"The limit is reached: {ColorLayerLimits.LayersPerUser} layers per user, {ColorLayerLimits.StylesPerLayer} styles per layer."),
            ColorWriteStatus.BadMoveTarget => (StatusCodes.Status400BadRequest, "moveTo must be another style of the same layer."),
            _ => throw new InvalidOperationException($"{result.Status} is not a refusal."),
        };
        AddError(message);
        await Send.ErrorsAsync(status, ct);
    }
}
