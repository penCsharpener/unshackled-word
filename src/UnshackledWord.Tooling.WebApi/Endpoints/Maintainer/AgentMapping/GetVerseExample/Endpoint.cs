using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentMapping.GetVerseExample;

[RequiresLogin]
public sealed class Endpoint : Endpoint<GetAgentVerseExampleRequest, AgentExampleResponse>
{
    private readonly IAgentExampleExporter _exporter;

    public Endpoint(IAgentExampleExporter exporter)
    {
        _exporter = exporter;
    }

    public override void Configure()
    {
        Get("agent/example/verse");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Turns the live (human-confirmed) mapping of one verse into a worked example for assets/agent-prompts: the package as the agent would have seen the verse had nobody confirmed it (dry run, nothing stored), the confirmed mapping as the answer, and a ready-to-paste Markdown block.");
    }

    public override async Task HandleAsync(GetAgentVerseExampleRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _exporter.ExportVerseAsync(req, userId, ct);
        if (result.Example is null)
        {
            AddError(result.Error ?? "Export failed.");
            await Send.ErrorsAsync(result.Outcome switch
            {
                AgentExampleOutcome.NotFound => StatusCodes.Status404NotFound,
                AgentExampleOutcome.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest,
            }, ct);

            return;
        }

        HttpContext.Response.Headers.CacheControl = "no-store";
        await Send.OkAsync(result.Example, ct);
    }
}

public sealed class Validator : Validator<GetAgentVerseExampleRequest>
{
    public Validator()
    {
        RuleFor(x => x.Ref).NotEmpty().MaximumLength(50);
        RuleFor(x => x.PromptVersion).MaximumLength(50).Matches("^(greek|hebrew)-v[1-9][0-9]*$").When(x => !string.IsNullOrWhiteSpace(x.PromptVersion));
        RuleFor(x => x.Mode).Must(m => m is null or "" or "redo" or "fill-open").WithMessage("mode must be redo or fill-open; lemma and lxx-tag are not supported yet.");
        RuleFor(x => x.Number).InclusiveBetween(1, 99).When(x => x.Number is not null);
    }
}
