using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books;

public sealed class ReadingsRouteGroupConfig : Group
{
    public ReadingsRouteGroupConfig()
    {
        Configure("book-readings", ep =>
        {
        });
    }
}
