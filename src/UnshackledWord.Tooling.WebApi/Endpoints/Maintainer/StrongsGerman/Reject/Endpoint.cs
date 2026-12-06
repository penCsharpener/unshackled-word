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

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.Reject;

[RequiresLogin]
public sealed class Endpoint : Endpoint<StrongsGermanTextKeyRequest, StrongsGermanStateResponse>
{
    private readonly StrongsGermanReviewService _service;

    public Endpoint(StrongsGermanReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("strongs-german/reject");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Rejects (deletes) the proposal of a key and kind; the approved text stays. Returns the new state. 409 without a proposal, 400 for a bad key or kind.");
    }

    public override async Task HandleAsync(StrongsGermanTextKeyRequest req, CancellationToken ct)
    {
        var result = await _service.RejectAsync(req.Key, req.Kind, ct);

        if (result.State is null)
        {
            AddError(result.Error ?? "Failed.");
            await Send.ErrorsAsync(StrongsGermanHttp.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(result.State, ct);
    }
}

public sealed class Validator : Validator<StrongsGermanTextKeyRequest>
{
    public Validator()
    {
        RuleFor(x => x).Must(x => StrongsGermanReviewService.CheckKey(x.Key, x.Kind) is null).WithMessage(x => StrongsGermanReviewService.CheckKey(x.Key, x.Kind));
    }
}
