using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.StudyGoals.Get;

/// <summary>One own study goal (roadmap 0047.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<GetStudyGoalRequest, object>
{
    private readonly StudyGoalService _service;

    public Endpoint(StudyGoalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("{id:int}");
        Group<StudyGoalsRouteGroupConfig>();
        Description(b => b.Produces<StudyGoalResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404));
        Summary(s => s.Summary = "One own study goal with its numbers and readings.");
    }

    public override async Task HandleAsync(GetStudyGoalRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.GetAsync(LibraryHttp.Caller(User).UserId, req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
