using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.StudyGoals.Delete;

/// <summary>Removes an own study goal (roadmap 0047.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<StudyGoalIdRequest, object>
{
    private readonly StudyGoalService _service;

    public Endpoint(StudyGoalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("{id:int}");
        Group<StudyGoalsRouteGroupConfig>();
        Description(b => b.Produces(204).Produces<LibraryProblem>(404));
        Summary(s => s.Summary = "Deletes an own study goal; its readings stay.");
    }

    public override async Task HandleAsync(StudyGoalIdRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.DeleteAsync(LibraryHttp.Caller(User).UserId, req.Id, ct);
        if (outcome.Status == LibraryStatus.Ok)
        {
            await Send.NoContentAsync(ct);
            return;
        }

        await Send.ResponseAsync(outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
