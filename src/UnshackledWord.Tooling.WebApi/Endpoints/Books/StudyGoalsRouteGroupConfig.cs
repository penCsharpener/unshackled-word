using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books;

public sealed class StudyGoalsRouteGroupConfig : Group
{
    public StudyGoalsRouteGroupConfig()
    {
        Configure("study-goals", ep =>
        {
        });
    }
}
