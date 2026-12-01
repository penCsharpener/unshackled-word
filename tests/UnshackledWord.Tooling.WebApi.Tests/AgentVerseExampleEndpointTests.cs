using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using Endpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentMapping.GetVerseExample.Endpoint;
using Validator = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentMapping.GetVerseExample.Validator;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Agent example export from a confirmed verse: Admin/Maintainer only (a reviewer gets 403), no-store, outcome to status code, validator.</summary>
public class AgentVerseExampleEndpointTests
{
    private sealed class FakeExporter(AgentExampleResult result) : IAgentExampleExporter
    {
        public int? UserId { get; private set; }

        public Task<AgentExampleResult> ExportAsync(GetAgentExampleRequest request, int userId, CancellationToken token = default) => throw new NotSupportedException();

        public Task<AgentExampleResult> ExportVerseAsync(GetAgentVerseExampleRequest request, int userId, CancellationToken token = default)
        {
            UserId = userId;
            return Task.FromResult(result);
        }
    }

    private static Endpoint Create(FakeExporter exporter) =>
        Factory.Create<Endpoint>(ctx => ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "test")), exporter);

    [Fact]
    public void RequiresLogin_AndOnlyAdminAndMaintainer_SoAReviewerGets403()
    {
        typeof(Endpoint).GetCustomAttributes(inherit: true).Select(a => a.GetType().Name).ShouldContain("RequiresLoginAttribute");

        var endpoint = Create(new FakeExporter(new AgentExampleResult()));
        endpoint.Definition.AllowedRoles!.OrderBy(r => r).ShouldBe(new[] { AppRoles.Admin, AppRoles.Maintainer }.OrderBy(r => r));
        endpoint.Definition.AllowedRoles!.ShouldNotContain(AppRoles.Reviewer);
    }

    [Fact]
    public async Task Ok_SendsTheExample_WithNoStore()
    {
        var example = new AgentExampleResponse { Mode = "redo", Ref = "Mk 1:6", PromptVersion = "greek-v2", PackageJson = "{}", AnswerJson = "{}", Markdown = "## Example: Mk 1:6" };
        var exporter = new FakeExporter(new AgentExampleResult { Outcome = AgentExampleOutcome.Ok, Example = example });
        var endpoint = Create(exporter);

        await endpoint.HandleAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        endpoint.HttpContext.Response.Headers.CacheControl.ToString().ShouldBe("no-store");
        endpoint.Response.Ref.ShouldBe("Mk 1:6");
        exporter.UserId.ShouldBe(42);
    }

    [Theory]
    [InlineData(AgentExampleOutcome.BadRequest, StatusCodes.Status400BadRequest)]
    [InlineData(AgentExampleOutcome.NotFound, StatusCodes.Status404NotFound)]
    [InlineData(AgentExampleOutcome.Conflict, StatusCodes.Status409Conflict)]
    public async Task Failure_MapsTheOutcomeToItsStatus(AgentExampleOutcome outcome, int status)
    {
        var endpoint = Create(new FakeExporter(new AgentExampleResult { Outcome = outcome, Error = "nope" }));

        await endpoint.HandleAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(status);
        endpoint.ValidationFailures.Single().ErrorMessage.ShouldBe("nope");
    }

    [Theory]
    [InlineData("Mk 1:6", null, null, null, true)]
    [InlineData("Mk 1:6", "greek-v1", "fill-open", 3, true)]
    [InlineData("", null, null, null, false)]
    [InlineData("Mk 1:6", "lemma-greek-v1", null, null, false)]
    [InlineData("Mk 1:6", null, "lemma", null, false)]
    [InlineData("Mk 1:6", null, null, 0, false)]
    [InlineData("Mk 1:6", null, null, 100, false)]
    public void Validator_ChecksRefVersionModeAndNumber(string reference, string? version, string? mode, int? number, bool valid) =>
        new Validator().Validate(new GetAgentVerseExampleRequest { Ref = reference, PromptVersion = version, Mode = mode, Number = number }).IsValid.ShouldBe(valid);
}
