using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.StudyGoals.Update;

/// <summary>Replaces an own study goal (roadmap 0047.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<UpdateStudyGoalRequest, object>
{
    private readonly StudyGoalService _service;

    public Endpoint(StudyGoalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("{id:int}");
        Group<StudyGoalsRouteGroupConfig>();
        Description(b => b.Produces<StudyGoalResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Replaces name, due date, state and books; no reading is changed or deleted.";
            s[409] = "`goalClosed`: of a goal that is not open only the state changes.";
        });
    }

    public override async Task HandleAsync(UpdateStudyGoalRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.UpdateAsync(LibraryHttp.Caller(User).UserId, req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
