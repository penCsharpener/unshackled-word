using System.Reflection;
using Shouldly;
using UnshackledWord.Tooling.WebApi.Auth;
using Xunit;
using Create = UnshackledWord.Tooling.WebApi.Endpoints.ColorGroups.Create;
using Delete = UnshackledWord.Tooling.WebApi.Endpoints.ColorGroups.Delete;
using Update = UnshackledWord.Tooling.WebApi.Endpoints.ColorGroups.Update;

namespace UnshackledWord.Tooling.WebApi.Tests;

public sealed class ColorGroupEndpointTests
{
    /// <summary>Everything is anonymous unless it opts in: without the attribute the roles of an endpoint are not checked.</summary>
    [Theory]
    [InlineData(typeof(Create.Endpoint))]
    [InlineData(typeof(Update.Endpoint))]
    [InlineData(typeof(Delete.Endpoint))]
    public void A_write_requires_login(Type endpoint) => endpoint.GetCustomAttribute<RequiresLoginAttribute>().ShouldNotBeNull();
}
