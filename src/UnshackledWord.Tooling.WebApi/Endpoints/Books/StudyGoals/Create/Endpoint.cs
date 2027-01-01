using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.StudyGoals.Create;

/// <summary>Creates a study goal (roadmap 0047.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<CreateStudyGoalRequest, object>
{
    private readonly StudyGoalService _service;

    public Endpoint(StudyGoalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("");
        Group<StudyGoalsRouteGroupConfig>();
        Description(b => b.Produces<StudyGoalResponse>(201).Produces<LibraryProblem>(400));
        Summary(s =>
        {
            s.Summary = "Creates a goal; books without a usable reading are started.";
            s[400] = "A field is invalid; `code` names it.";
        });
    }

    public override async Task HandleAsync(CreateStudyGoalRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.CreateAsync(LibraryHttp.Caller(User).UserId, req, ct);
        var status = outcome.Status == LibraryStatus.Ok ? StatusCodes.Status201Created : LibraryHttp.StatusCode(outcome.Status);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, status, ct);
    }
}
