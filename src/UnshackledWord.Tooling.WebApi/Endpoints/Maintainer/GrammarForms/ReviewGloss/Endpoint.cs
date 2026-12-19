using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms.Glosses;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.ReviewGloss;

/// <summary>Maintainer: confirms, edits or rejects one form gloss (roadmap 0037.7f).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ReviewFormGlossRequest, ReviewFormGlossResponse>
{
    private readonly FormGlossRepository _repository;

    public Endpoint(FormGlossRepository repository) => _repository = repository;

    public override void Configure()
    {
        Put("grammar-forms/glosses");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Reviews one gloss (`lemmaKey`, `code`, `suffix`): action `confirm` (keeps text and source), `edit` (`gloss` replaces the text; saved confirmed as human; same checks as the run validator) or `reject`. Answers the gloss as stored. 400 for a bad action or text, 404 for an unknown gloss.");
    }

    public override async Task HandleAsync(ReviewFormGlossRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var action = req.Action.Trim().ToLowerInvariant();
        string status;
        string? gloss = null;
        string? source = null;

        switch (action)
        {
            case "confirm":
                status = FormGlossStatus.Confirmed;
                break;
            case "reject":
                status = FormGlossStatus.Rejected;
                break;
            case "edit":
                var broken = FormGlossValidator.CheckGloss(req.Gloss, out gloss);

                if (broken is not null)
                {
                    AddError(r => r.Gloss!, broken);
                    await Send.ErrorsAsync(StatusCodes.Status400BadRequest, ct);

                    return;
                }

                status = FormGlossStatus.Confirmed;
                source = FormGlossSource.Human;
                break;
            default:
                AddError(r => r.Action, "Unknown action.");
                await Send.ErrorsAsync(StatusCodes.Status400BadRequest, ct);

                return;
        }

        var result = await _repository.ReviewAsync(req.LemmaKey, req.Code, req.Suffix ?? string.Empty, status, gloss, source, userId, ct);

        if (result is null)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        await Send.OkAsync(result, ct);
    }
}
