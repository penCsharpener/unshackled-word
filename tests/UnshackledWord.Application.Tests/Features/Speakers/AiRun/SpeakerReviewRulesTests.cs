using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;

namespace UnshackledWord.Application.Tests.Features.Speakers.AiRun;

public class SpeakerReviewRulesTests
{
    private static SpeakerStepValueRow Word(int position, int? speakerId = null, string? origin = "open") =>
        new() { StepWordId = position, LxxRefId = 40022042, Position = position, Text = "λόγος", Origin = origin, SpeakerId = speakerId };

    private static SpeakerRunItemRecord Item(params SpeakerStepValueRow[] words) => new(1, 7, "m", 40, 22, "speaker", 5, null, "high", "r",
        words.Select(w => new SpeakerProposalWord(w.LxxRefId, w.Position, w.Occurrence, 42, 0, null, null)).ToList(),
        SpeakerProposalRules.BaseHash(words), "pending", null, DateTimeOffset.UnixEpoch, null, null);

    [Theory]
    [InlineData(SpeakerTagRules.AiSource)]
    [InlineData(SpeakerTagRules.HumanSource)]
    public void The_changes_carry_the_source(string source)
    {
        var word = Word(1);

        SpeakerReviewRules.Changes(Item(word), [word], 5, source)!.Single().After!.Source.ShouldBe(source);
    }

    [Fact]
    public void A_word_that_the_source_already_says_so_gets_no_tag()
    {
        var word = Word(1, 5, "span");

        SpeakerReviewRules.Changes(Item(word), [word], 5, SpeakerTagRules.AiSource).ShouldBeEmpty();
    }

    [Fact]
    public void A_gone_changed_or_confirmed_word_is_stale_and_other_words_do_not_matter()
    {
        var word = Word(1);
        var item = Item(word);

        SpeakerReviewRules.IsStale(item, [word, Word(2)]).ShouldBeFalse();
        SpeakerReviewRules.IsStale(item, [Word(2)]).ShouldBeTrue();
        SpeakerReviewRules.Changes(item, [Word(1, 9, "span")], 5, SpeakerTagRules.AiSource).ShouldBeNull();
        var tagged = Word(1);
        tagged.HasTag = true;
        SpeakerReviewRules.Changes(item, [tagged], 5, SpeakerTagRules.AiSource).ShouldBeNull();
    }
}
