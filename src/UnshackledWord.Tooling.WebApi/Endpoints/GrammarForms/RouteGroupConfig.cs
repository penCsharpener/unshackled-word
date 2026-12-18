using FastEndpoints;

namespace UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms;

public sealed class RouteGroupConfig : Group
{
    public RouteGroupConfig()
    {
        Configure("grammar", ep =>
        {
        });
    }
}
