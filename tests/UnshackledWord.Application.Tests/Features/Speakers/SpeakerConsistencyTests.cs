using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Tests.Features.Speakers;

/// <summary>Roadmap 0041.5g: the rules of the consistency report, the Septuagint colour among them.</summary>
public class SpeakerConsistencyTests
{
    private static Dictionary<int, SpeakerOriginalWord> Originals(params (int Id, int? Speaker)[] words) =>
        words.ToDictionary(w => w.Id, w => new SpeakerOriginalWord(w.Id, 19010001, "x", w.Speaker is { } s ? new SpeakerValue(s, [], "source") : null));

    [Theory]
    [InlineData(new[] { 1 }, SpeakerLxxCase.Coloured, 7)]
    [InlineData(new[] { 1, 2 }, SpeakerLxxCase.Coloured, 7)]
    [InlineData(new[] { 1, 3 }, SpeakerLxxCase.Disagree, null)]
    [InlineData(new[] { 1, 4 }, SpeakerLxxCase.Disagree, null)]
    [InlineData(new[] { 4, 5 }, SpeakerLxxCase.Narrator, null)]
    [InlineData(new int[0], SpeakerLxxCase.NoLink, null)]
    [InlineData(new[] { 1, 99 }, SpeakerLxxCase.OutsideChapter, null)]
    public void A_septuagint_word_needs_links_that_agree(int[] links, SpeakerLxxCase expected, int? speaker)
    {
        var originals = Originals((1, 7), (2, 7), (3, 8), (4, null), (5, null));

        SpeakerConsistency.Lxx(links, originals).ShouldBe((expected, speaker));
    }

    [Theory]
    [InlineData(7, new[] { 7, 7 }, SpeakerGermanCase.Consistent)]
    [InlineData(null, new int[0], SpeakerGermanCase.Consistent)]
    [InlineData(7, new int[0], SpeakerGermanCase.Consistent)]
    [InlineData(7, new[] { 8 }, SpeakerGermanCase.Differs)]
    [InlineData(7, new[] { 7, 0 }, SpeakerGermanCase.Differs)]
    [InlineData(null, new[] { 7, 7 }, SpeakerGermanCase.Missing)]
    [InlineData(7, new[] { 0 }, SpeakerGermanCase.Unsupported)]
    [InlineData(null, new[] { 7, 0 }, SpeakerGermanCase.Mixed)]
    public void A_german_word_is_compared_with_its_linked_originals(int? shown, int[] linked, SpeakerGermanCase expected)
    {
        // 0 = the linked word has no speaker
        SpeakerConsistency.German(shown, linked.Select(s => s == 0 ? (int?)null : s).ToList()).ShouldBe(expected);
    }

    private sealed class Repository(List<SpeakerGermanRow> german, List<SpeakerStepValueRow> values) : ISpeakerChapterRepository
    {
        public Task<IReadOnlyList<SpeakerGermanRow>> GetGermanRowsAsync(int bibleBookId, int chapter, int level, CancellationToken token = default)
            => Task.FromResult<IReadOnlyList<SpeakerGermanRow>>(german);

        public Task<IReadOnlyList<SpeakerStepValueRow>> GetStepValuesAsync(bool hebrew, IReadOnlyCollection<int> stepWordIds, CancellationToken token = default)
            => Task.FromResult<IReadOnlyList<SpeakerStepValueRow>>(values.Where(v => stepWordIds.Contains(v.StepWordId)).ToList());

        public Task<IReadOnlyList<SpeakerRow>> GetSpeakersAsync(IReadOnlyCollection<int> ids, CancellationToken token = default)
            => Task.FromResult<IReadOnlyList<SpeakerRow>>([]);
    }

    /// <summary>
    /// A confirmed own tag decides the colour of the linked word, and links go by STEP id, so a different verse numbering (English <c>LxxRefId</c> of
    /// the word, Hebrew verse of the chapter) changes nothing.
    /// </summary>
    [Fact]
    public async Task The_words_of_a_chapter_carry_own_tags_under_a_differing_numbering()
    {
        const int english = 19011000;
        var values = new List<SpeakerStepValueRow>
        {
            new() { StepWordId = 1, LxxRefId = english, Position = 1, Text = "א", SpeakerId = 7, Origin = "span", HasTag = true, TagSpeakerId = 8, TagWordHash = SourceKey.Hash("א") },
            new() { StepWordId = 2, LxxRefId = english, Position = 2, Text = "ב", SpeakerId = 7, Origin = "span", HasTag = true },
        };
        values[1].TagWordHash = SourceKey.Hash("ב"); // set to the narrator
        var german = new List<SpeakerGermanRow> { new() { HebRefId = 19010001, Position = 1, Text = "Warum", StepWordId = 1 } };
        var mapping = Substitute.For<IVerseMappingRepository>();
        mapping.GetChapterOriginalWordsAsync(true, 19, 10, Arg.Any<CancellationToken>()).Returns(
        [
            new ChapterOriginalWordRow { Id = 1, HebRefId = 19010001, Position = 1 },
            new ChapterOriginalWordRow { Id = 2, HebRefId = 19010001, Position = 2 },
        ]);
        var service = new SpeakerChapterReadService(new Repository(german, values), mapping);

        var words = await service.GetWordsAsync(19, 10, 200);

        SpeakerConsistency.Lxx([1], words.Originals).ShouldBe((SpeakerLxxCase.Coloured, 8));
        SpeakerConsistency.Lxx([2], words.Originals).ShouldBe((SpeakerLxxCase.Narrator, null));
        SpeakerConsistency.Lxx([1, 2], words.Originals).Case.ShouldBe(SpeakerLxxCase.Disagree);
        var word = words.German.ShouldHaveSingleItem();
        word.Value!.SpeakerId.ShouldBe(8);
        word.Linked.ShouldHaveSingleItem().Value!.SpeakerId.ShouldBe(8);
    }
}
