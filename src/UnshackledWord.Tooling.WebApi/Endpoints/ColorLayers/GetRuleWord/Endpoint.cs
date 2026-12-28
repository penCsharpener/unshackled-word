using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.GetRuleWord;

/// <summary>Which occurrences of a rule colour one German word (roadmap 0044.8g), so that "only here" can leave them out.</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<GetColorRuleWordRequest, ColorRuleWordResponse>
{
    private readonly ColorChapterService _service;

    public Endpoint(ColorChapterService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("{id:int}/bulkTags/{tagId:int}/word");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorRuleWordResponse>(200).ProducesProblem(404));
        Summary(s => s.Summary = "The occurrences of a rule that colour the shown German word at `position` of `verse`, at `level`.");
    }

    public override async Task HandleAsync(GetColorRuleWordRequest req, CancellationToken ct)
    {
        NoStore();
        if (await _service.RuleWordAsync(Viewer, req, ct) is not { } response)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        await Send.ResponseAsync(response, StatusCodes.Status200OK, ct);
    }
}
