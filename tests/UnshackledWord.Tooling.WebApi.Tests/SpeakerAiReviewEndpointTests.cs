using FastEndpoints;
using UnshackledWord.Domain.WebApi.Speakers;
using DecideEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.ProposalDecide.Endpoint;
using DecideValidator = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.ProposalDecide.Validator;
using ListEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.ProposalList.Endpoint;
using ListValidator = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.ProposalList.Validator;
using PreviewEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.ProposalPreview.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0041.8c: roles and validators of the review endpoints of AI proposals.</summary>
public class SpeakerAiReviewEndpointTests
{
    [Fact]
    public void Every_endpoint_requires_a_login_and_a_maintainer_role()
    {
        new[] { typeof(ListEndpoint), typeof(PreviewEndpoint), typeof(DecideEndpoint) }
            .ShouldAllBe(t => t.GetCustomAttributes(true).Any(a => a.GetType().Name == "RequiresLoginAttribute"));

        object[] dependencies = [null!];
        new[]
            {
                Factory.Create<ListEndpoint>(dependencies).Definition, Factory.Create<PreviewEndpoint>(dependencies).Definition,
                Factory.Create<DecideEndpoint>(dependencies).Definition,
            }
            .ShouldAllBe(d => d.AllowedRoles!.Order().SequenceEqual(new[] { "admin", "maintainer" }));
    }

    // FastEndpoints refuses to start when two validators claim one request type
    [Fact]
    public void No_speaker_request_type_has_two_validators()
    {
        var doubled = typeof(ListEndpoint).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.BaseType is { IsGenericType: true } b && b.GetGenericTypeDefinition() == typeof(Validator<>))
            .GroupBy(t => t.BaseType!.GetGenericArguments()[0])
            .Where(g => g.Count() > 1 && g.Key.Name.Contains("Speaker"))
            .Select(g => g.Key.Name);

        doubled.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("accept", new[] { 1, 2 }, null, false, true)]
    [InlineData("reject", new[] { 1 }, null, false, true)]
    [InlineData("change", new[] { 1 }, 5, false, true)]
    [InlineData("change", new[] { 1 }, null, true, true)]
    [InlineData("change", new[] { 1 }, null, false, false)]
    [InlineData("change", new[] { 1 }, 5, true, false)]
    [InlineData("change", new[] { 1, 2 }, 5, false, false)]
    [InlineData("accept", new[] { 1 }, 5, false, false)]
    [InlineData("accept", new int[0], null, false, false)]
    [InlineData("accept", new[] { 1, 1 }, null, false, false)]
    [InlineData("delete", new[] { 1 }, null, false, false)]
    public void Decide_is_validated(string action, int[] ids, int? speakerId, bool narrator, bool valid)
    {
        var request = new DecideSpeakerRunProposalsRequest { Action = action, Ids = [.. ids], SpeakerId = speakerId, Narrator = narrator };

        new DecideValidator().Validate(request).IsValid.ShouldBe(valid);
    }

    [Fact]
    public void Decide_takes_at_most_fifty_ids()
    {
        var request = new DecideSpeakerRunProposalsRequest { Action = "accept", Ids = [.. Enumerable.Range(1, 51)] };

        new DecideValidator().Validate(request).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("pending", null, null, 20, true)]
    [InlineData("decided", 40, "low", 50, true)]
    [InlineData("unknown", null, "high", 1, true)]
    [InlineData("all", null, null, 20, false)]
    [InlineData("pending", 67, null, 20, false)]
    [InlineData("pending", null, "medium", 20, false)]
    [InlineData("pending", null, null, 51, false)]
    public void The_list_is_validated(string state, int? book, string? confidence, int pageSize, bool valid)
    {
        var request = new ListSpeakerRunProposalsRequest { State = state, BibleBookId = book, Confidence = confidence, PageSize = pageSize };

        new ListValidator().Validate(request).IsValid.ShouldBe(valid);
    }
}
