using FastEndpoints;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Reading;

namespace UnshackledWord.Tooling.WebApi.Tests;

public class ReadingEndpointTests
{
    /// <summary>Reading progress is personal data: RequiresLogin is the 401 for anonymous callers, and it must not be forgotten on a new endpoint.</summary>
    [Fact]
    public void EveryReadingEndpoint_ShouldRequireLogin()
    {
        var endpoints = typeof(RouteGroupConfig).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(BaseEndpoint).IsAssignableFrom(t) && t.Namespace!.StartsWith(typeof(RouteGroupConfig).Namespace!, StringComparison.Ordinal))
            .ToArray();

        endpoints.Length.ShouldBe(7);
        foreach (var endpoint in endpoints)
        {
            endpoint.GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldNotBeEmpty(endpoint.FullName);
        }
    }
}
