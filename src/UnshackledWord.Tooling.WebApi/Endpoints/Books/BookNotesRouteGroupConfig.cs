using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books;

public sealed class BookNotesRouteGroupConfig : Group
{
    public BookNotesRouteGroupConfig()
    {
        Configure("book-notes", ep =>
        {
        });
    }
}
