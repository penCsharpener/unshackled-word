using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Dashboard;

public sealed class RouteGroupConfig : Group
{
    public RouteGroupConfig()
    {
        Configure("dashboard", ep =>
        {
        });
    }
}
