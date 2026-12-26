using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers.SearchSpeakers;

/// <summary>Speakers for the picker of the editor (roadmap 0041.6). Login only: every signed-in user will suggest speakers (0041.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SearchSpeakersRequest, SearchSpeakersResponse>
{
    private readonly ISpeakerTagRepository _repository;

    public Endpoint(ISpeakerTagRepository repository)
    {
        _repository = repository;
    }

    public override void Configure()
    {
        Get(string.Empty);
        Group<RouteGroupConfig>();
    }

    public override async Task HandleAsync(SearchSpeakersRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        var speakers = await _repository.SearchAsync(req.Q, req.Limit, ct);
        await Send.OkAsync(new SearchSpeakersResponse
        {
            Speakers = speakers.Select(s => new SpeakerResponse { Id = s.Id, Key = s.Key, NameDe = s.NameDe, NameEn = s.NameEn, ColorRank = s.ColorRank }).ToList(),
        }, ct);
    }
}

public sealed class Validator : Validator<SearchSpeakersRequest>
{
    public Validator()
    {
        RuleFor(x => x.Q).MaximumLength(100);
        RuleFor(x => x.Limit).InclusiveBetween(1, 50);
    }
}
