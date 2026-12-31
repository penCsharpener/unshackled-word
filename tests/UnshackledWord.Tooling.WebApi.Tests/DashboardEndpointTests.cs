using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Dashboard;
using UnshackledWord.Tooling.WebApi.Auth;
using Activity = UnshackledWord.Tooling.WebApi.Endpoints.Dashboard.Activity;
using OpenCounts = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.OpenCounts;

namespace UnshackledWord.Tooling.WebApi.Tests;

public class DashboardEndpointTests
{
    [Theory]
    [InlineData(typeof(Activity.Endpoint))]
    [InlineData(typeof(OpenCounts.Endpoint))]
    public void Endpoint_ShouldRequireLogin(Type endpoint) =>
        endpoint.GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldNotBeEmpty();

    [Theory]
    [InlineData("Europe/Berlin", true)]
    [InlineData("America/Argentina/Buenos_Aires", true)]
    [InlineData("UTC", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("Europe/Nowhere", false)]
    [InlineData("W. Europe Standard Time", false)]
    [InlineData("+02:00", false)]
    public async Task Validator_ShouldAcceptOnlyIanaNames(string? timeZone, bool valid)
    {
        var validator = new GetActivityRequestValidator((_, _) => Task.FromResult(true));

        var result = await validator.ValidateAsync(new GetActivityRequest { TimeZone = timeZone }, TestContext.Current.CancellationToken);

        result.IsValid.ShouldBe(valid);
    }

    [Fact]
    public async Task Validator_ShouldRefuseAZonePostgresDoesNotKnow()
    {
        var validator = new GetActivityRequestValidator((_, _) => Task.FromResult(false));

        var result = await validator.ValidateAsync(new GetActivityRequest { TimeZone = "Europe/Berlin" }, TestContext.Current.CancellationToken);

        result.IsValid.ShouldBeFalse();
    }
}
