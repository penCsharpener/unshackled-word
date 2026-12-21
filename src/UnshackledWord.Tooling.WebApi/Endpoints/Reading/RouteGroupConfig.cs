using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Reading;

public sealed class RouteGroupConfig : Group
{
    public RouteGroupConfig()
    {
        Configure("reading", ep =>
        {
        });
    }
}
