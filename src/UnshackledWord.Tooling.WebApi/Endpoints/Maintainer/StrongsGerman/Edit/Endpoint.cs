using FastEndpoints;
using FluentValidation;
using System.Security.Claims;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.StrongsGerman;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.Edit;

[RequiresLogin]
public sealed class Endpoint : Endpoint<EditStrongsGermanTextRequest, StrongsGermanStateResponse>
{
    private readonly StrongsGermanReviewService _service;

    public Endpoint(StrongsGermanReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("strongs-german/edit");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Saves the maintainer own German text of a key and kind as approved (source human, hash of the current English text) and discards the proposal. Plain text, 1 to 20000 characters, no markup. Returns the new state. 400 for a bad key, kind or text.");
    }

    public override async Task HandleAsync(EditStrongsGermanTextRequest req, CancellationToken ct)
    {
        var result = await _service.EditAsync(req.Key, req.Kind, req.Text, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (result.State is null)
        {
            AddError(result.Error ?? "Failed.");
            await Send.ErrorsAsync(StrongsGermanHttp.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(result.State, ct);
    }
}

public sealed class Validator : Validator<EditStrongsGermanTextRequest>
{
    public Validator()
    {
        RuleFor(x => x).Must(x => StrongsGermanReviewService.CheckKey(x.Key, x.Kind) is null).WithMessage(x => StrongsGermanReviewService.CheckKey(x.Key, x.Kind));
        RuleFor(x => x.Text).NotEmpty().MaximumLength(UnshackledWord.Domain.Models.Dbo.StrongsGerman.StrongsGermanText.MaxTextLength);
    }
}
