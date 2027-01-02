using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Places;

public sealed class RouteGroupConfig : Group
{
    public RouteGroupConfig()
    {
        Configure("places", ep =>
        {
        });
    }
}
