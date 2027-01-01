using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books;

public sealed class MyBooksRouteGroupConfig : Group
{
    public MyBooksRouteGroupConfig()
    {
        Configure("my-books", ep =>
        {
        });
    }
}
