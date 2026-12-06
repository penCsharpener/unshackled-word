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

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.Translate;

/// <summary>Translates the lexicon text and dictionary parts of one Strong's entry to German (roadmap 0036.2); the result is a proposal.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<StrongsGermanTranslateRequest, StrongsGermanTranslateResponse>
{
    private readonly StrongsGermanTranslateService _service;

    public Endpoint(StrongsGermanTranslateService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("strongs-german/translate");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Translates one Strong's entry with the AI (strongs, profile, optional model and kinds of lexicon, derivation, strongsDef; kjvDef is never translated) and stores every accepted text as a proposal (source ai, hash of the English text, model, run id; an approved text stays). One synchronous model call (a second one for rejected texts); it is an agent run of mode strongs-german, so the cost shows in the run list. Returns items per text: outcome proposed with the new state (approved and proposed row), rejected (validator rule, not stored) or skipped (no English, too long). 400 for a bad request or an unusable key, 404 without any English text, 502 when the provider fails.");
    }

    public override async Task HandleAsync(StrongsGermanTranslateRequest req, CancellationToken ct)
    {
        var result = await _service.TranslateAsync(req, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (result.Response is null)
        {
            AddError(result.Error ?? "Translation failed.");
            await Send.ErrorsAsync(StrongsGermanHttp.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(result.Response, ct);
    }
}

public sealed class Validator : Validator<StrongsGermanTranslateRequest>
{
    public Validator()
    {
        RuleFor(x => x.Strongs).NotEmpty().Matches("^[GHgh][0-9]{1,5}[A-Za-z]{0,3}$").WithMessage("strongs must be a Strong's number such as H1254 or G0094.");
        RuleFor(x => x.Profile).NotEmpty();
        RuleFor(x => x.Kinds).Must(k => k is null || (k.Count is >= 1 and <= 3 && k.All(StrongsGermanSources.IsTranslatable)))
            .WithMessage("kinds may hold lexicon, derivation and strongsDef (kjvDef is never translated).");
    }
}
