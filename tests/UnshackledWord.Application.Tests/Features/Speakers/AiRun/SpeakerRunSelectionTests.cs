using UnshackledWord.Application.Features.Speakers.AiRun;
using static UnshackledWord.Application.Tests.Features.Speakers.AiRun.SpeakerAiRunFixtures;

namespace UnshackledWord.Application.Tests.Features.Speakers.AiRun;

public class SpeakerRunSelectionTests
{
    [Fact]
    public void Each_selection_takes_its_words()
    {
        var narrator = Word(43001001, 1, "a", Narrator);
        var open = Word(43001001, 2, "b", Open(Jesus));
        var sure = Word(43001001, 3, "c", Says(Jesus));
        var unsure = Word(43001001, 4, "d", Says(Jesus, God));
        var all = new[] { narrator, open, sure, unsure };

        List<int> Asked(string selection) => all.Where(w => SpeakerRunSelections.IsAsked(selection, w, false, false)).Select(w => w.Position).ToList();

        Asked(SpeakerRunSelections.Gaps).ShouldBe([2]);
        Asked(SpeakerRunSelections.Uncertain).ShouldBe([4]);
        Asked(SpeakerRunSelections.Range).ShouldBe([1, 2, 3, 4]);
        Asked(SpeakerRunSelections.Calibration).ShouldBe([2, 3, 4]);
    }

    [Fact]
    public void Confirmed_is_never_asked_and_answered_only_again_or_for_a_calibration()
    {
        var word = Word(43001001, 1, "a", Open());

        SpeakerRunSelections.IsAsked(SpeakerRunSelections.Gaps, word, true, false).ShouldBeFalse();
        SpeakerRunSelections.IsAsked(SpeakerRunSelections.Gaps, word, true, true).ShouldBeTrue();
        SpeakerRunSelections.IsAsked(SpeakerRunSelections.Calibration, word, true, false).ShouldBeTrue();
        word.HasTag = true;
        SpeakerRunSelections.IsAsked(SpeakerRunSelections.Gaps, word, false, true).ShouldBeFalse();
        SpeakerRunSelections.IsValid("gaps").ShouldBeTrue();
        SpeakerRunSelections.IsValid("all").ShouldBeFalse();
    }

    [Fact]
    public void Passages_join_following_verses_of_a_chapter_and_are_cut_after_twelve()
    {
        var verses = new[] { 1001001, 1001001, 1001002, 1001004, 1002005 }.Concat(Enumerable.Range(1, 26).Select(v => 2001000 + v));

        SpeakerRunPassages.Group(verses).Select(p => (p.BibleBookId, p.Chapter, p.FromVerse, p.ToVerse)).ShouldBe(
            [(1, 1, 1, 2), (1, 1, 4, 4), (1, 2, 5, 5), (2, 1, 1, 12), (2, 1, 13, 24), (2, 1, 25, 26)]);
        SpeakerRunPassages.Group(verses, 2).Count.ShouldBe(2);
        SpeakerRunPassages.Group([1001999, 1002000]).Count.ShouldBe(2);
    }
}
