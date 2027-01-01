using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books;

public sealed class RouteGroupConfig : Group
{
    public RouteGroupConfig()
    {
        Configure("library", ep =>
        {
        });
    }
}
