using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers;

public sealed class RouteGroupConfig : Group
{
    public RouteGroupConfig()
    {
        Configure("speakers", ep =>
        {
        });
    }
}
