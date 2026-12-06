using NSubstitute;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;

namespace UnshackledWord.Application.Tests.Features.StrongsGerman;

/// <summary>Roadmap 0036.2: approve, edit and reject return the new state; the state marks outdated texts.</summary>
public class StrongsGermanReviewServiceTests
{
    private static StrongsGermanTextDbo Row(string status, string text, string? hash = null, string source = "ai") =>
        new() { Key = "H1254", Kind = "strongsDef", Status = status, Text = text, Source = source, SourceHash = hash, Model = "m" };

    private static (StrongsGermanReviewService Service, IStrongsGermanTextRepository Texts) Create(params StrongsGermanTextDbo[] rows)
    {
        var texts = Substitute.For<IStrongsGermanTextRepository>();
        texts.GetByKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(rows);
        texts.GetDictionaryEntryAsync("H1254", Arg.Any<CancellationToken>()).Returns(new StrongsDictionaryEntry("H1254", "x", null, null, "to create", null));

        return (new StrongsGermanReviewService(texts, Substitute.For<IStrongsLexiconRepository>()), texts);
    }

    [Fact]
    public void BuildState_ShowsBothRows_AndMarksAHashThatDiffers()
    {
        var current = StrongsGermanText.HashSource("to create");
        var state = StrongsGermanReviewService.BuildState("H1254", "strongsDef", [Row("approved", "erschaffen", "old"), Row("proposed", "schaffen", current)], "to create");

        state.Approved!.Outdated.ShouldBeTrue();
        state.Proposed!.Outdated.ShouldBeFalse();
        state.Proposed.Text.ShouldBe("schaffen");
    }

    [Fact]
    public async Task Approve_WithoutAProposal_IsAConflict()
    {
        var (service, texts) = Create();
        texts.ApproveAsync("H1254", "strongsDef", 5, Arg.Any<CancellationToken>()).Returns(false);

        (await service.ApproveAsync("H1254", "strongsDef", 5)).Outcome.ShouldBe(StrongsGermanReviewOutcome.NoProposal);
    }

    [Fact]
    public async Task Approve_ReturnsTheNewState()
    {
        var (service, texts) = Create(Row("approved", "erschaffen"));
        texts.ApproveAsync("H1254", "strongsDef", 5, Arg.Any<CancellationToken>()).Returns(true);

        var result = await service.ApproveAsync("H1254", "strongsDef", 5);

        result.Outcome.ShouldBe(StrongsGermanReviewOutcome.Ok);
        result.State!.Approved!.Text.ShouldBe("erschaffen");
        result.State.Proposed.ShouldBeNull();
    }

    [Fact]
    public async Task Edit_SavesCleanedHumanText_WithTheHashOfTheCurrentEnglish()
    {
        var (service, texts) = Create(Row("approved", "von Hand", source: "human"));

        var result = await service.EditAsync("H1254", "strongsDef", "von Hand  \r\n", 5);

        result.Outcome.ShouldBe(StrongsGermanReviewOutcome.Ok);
        await texts.Received(1).SaveHumanAsync("H1254", "strongsDef", "von Hand", StrongsGermanText.HashSource("to create"), 5, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("<b>fett</b>")]
    public async Task Edit_RefusesEmptyOrMarkupText(string text)
    {
        var (service, texts) = Create();

        (await service.EditAsync("H1254", "strongsDef", text, 5)).Outcome.ShouldBe(StrongsGermanReviewOutcome.Invalid);
        await texts.DidNotReceive().SaveHumanAsync(default!, default!, default!, default, default, default);
    }

    [Fact]
    public async Task Reject_DeletesTheProposal_AndAnUnknownKindIsInvalid()
    {
        var (service, texts) = Create();
        texts.DeleteProposalAsync("H1254", "strongsDef", Arg.Any<CancellationToken>()).Returns(true, false);

        (await service.RejectAsync("H1254", "strongsDef")).Outcome.ShouldBe(StrongsGermanReviewOutcome.Ok);
        (await service.RejectAsync("H1254", "strongsDef")).Outcome.ShouldBe(StrongsGermanReviewOutcome.NoProposal);
        (await service.RejectAsync("H1254", "nope")).Outcome.ShouldBe(StrongsGermanReviewOutcome.Invalid);
    }
}
