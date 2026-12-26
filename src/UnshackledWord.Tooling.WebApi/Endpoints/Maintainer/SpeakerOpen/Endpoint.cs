using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerOpen;

/// <summary>"Offen" of the speaker review (roadmap 0041.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<GetOpenSpeakersRequest, OpenSpeakersResponse>
{
    private readonly SpeakerOpenService _service;

    public Endpoint(SpeakerOpenService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("speakers/open");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Maintainer: passages whose speaker the source leaves open (`bibleBookId`, `page`, `pageSize` 1..200), own tags that are "
                                 + "not applied any more and the counts of the import report.");
    }

    public override async Task HandleAsync(GetOpenSpeakersRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync(await _service.GetAsync(req, ct), ct);
    }
}

public sealed class Validator : Validator<GetOpenSpeakersRequest>
{
    public Validator()
    {
        RuleFor(x => x.BibleBookId).InclusiveBetween(1, 66);
        RuleFor(x => x.Page).InclusiveBetween(1, 100_000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
    }
}
