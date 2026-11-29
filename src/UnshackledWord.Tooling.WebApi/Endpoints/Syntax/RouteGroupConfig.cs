using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Syntax;

public sealed class RouteGroupConfig : Group
{
    public RouteGroupConfig()
    {
        Configure("syntax", ep =>
        {
        });
    }
}
