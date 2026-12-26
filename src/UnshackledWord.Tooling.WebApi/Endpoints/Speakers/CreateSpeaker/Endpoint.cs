using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers.CreateSpeaker;

/// <summary>Maintainer creates a speaker the list lacks (roadmap 0041.6): key from the English name, next free colour rank.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<CreateSpeakerRequest, object>
{
    private readonly ISpeakerTagRepository _repository;

    public Endpoint(ISpeakerTagRepository repository)
    {
        _repository = repository;
    }

    public override void Configure()
    {
        Post(string.Empty);
        Group<RouteGroupConfig>();
        Description(b => b.Produces<SpeakerResponse>(201).ProducesProblem(400).ProducesProblem(403).ProducesProblem(409));
    }

    public override async Task HandleAsync(CreateSpeakerRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        if (!User.HasWriteRole())
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        SpeakerRow? speaker;
        try
        {
            speaker = await _repository.CreateAsync(req.NameDe.Trim(), req.NameEn.Trim(), userId, ct);
        }
        catch (SpeakersNotImportedException)
        {
            AddError("Run the setup step \"speakers\" first.");
            await Send.ErrorsAsync(StatusCodes.Status409Conflict, ct);
            return;
        }

        if (speaker is null)
        {
            AddError("A speaker with these names exists already.");
            await Send.ErrorsAsync(StatusCodes.Status409Conflict, ct);
            return;
        }

        await Send.ResponseAsync(new SpeakerResponse
        {
            Id = speaker.Id, Key = speaker.Key, NameDe = speaker.NameDe, NameEn = speaker.NameEn, ColorRank = speaker.ColorRank,
        }, StatusCodes.Status201Created, ct);
    }
}

public sealed class Validator : Validator<CreateSpeakerRequest>
{
    public Validator()
    {
        RuleFor(x => x.NameDe).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(120).Must(SingleLine).WithMessage("No control characters.");
        RuleFor(x => x.NameEn).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(120).Must(SingleLine).WithMessage("No control characters.");
    }

    private static bool SingleLine(string name) => !name.Any(char.IsControl);
}
