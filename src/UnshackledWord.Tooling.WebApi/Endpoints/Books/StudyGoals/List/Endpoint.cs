using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.StudyGoals.List;

/// <summary>The own study goals (roadmap 0047.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListStudyGoalsRequest, object>
{
    private readonly StudyGoalService _service;

    public Endpoint(StudyGoalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("");
        Group<StudyGoalsRouteGroupConfig>();
        Description(b => b.Produces<StudyGoalListResponse>(200).Produces<LibraryProblem>(400));
        Summary(s => s.Summary = "Own study goals with their numbers: open ones by due date, then the others, newest first.");
    }

    public override async Task HandleAsync(ListStudyGoalsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.ListAsync(LibraryHttp.Caller(User).UserId, req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
