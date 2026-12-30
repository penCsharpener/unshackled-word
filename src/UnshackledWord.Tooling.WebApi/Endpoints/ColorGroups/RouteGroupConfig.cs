using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorGroups;

public sealed class RouteGroupConfig : Group
{
    public RouteGroupConfig()
    {
        Configure("colorGroups", ep =>
        {
        });
    }
}
