using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers;

public sealed class RouteGroupConfig : Group
{
    public RouteGroupConfig()
    {
        Configure("colorLayers", ep =>
        {
        });
    }
}
