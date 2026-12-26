using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Tests.Features.Speakers;

/// <summary>Roadmap 0041.4: ranges, speaker list and origins of the chapter answer.</summary>
public class SpeakerChapterReadServiceTests
{
    private sealed class FakeRepository : ISpeakerChapterRepository
    {
        public List<SpeakerGermanRow> German { get; } = [];
        public List<SpeakerStepValueRow> Values { get; } = [];

        public Task<IReadOnlyList<SpeakerGermanRow>> GetGermanRowsAsync(int bibleBookId, int chapter, int level, CancellationToken token = default)
            => Task.FromResult<IReadOnlyList<SpeakerGermanRow>>(German);

        public Task<IReadOnlyList<SpeakerStepValueRow>> GetStepValuesAsync(bool hebrew, IReadOnlyCollection<int> stepWordIds, CancellationToken token = default)
            => Task.FromResult<IReadOnlyList<SpeakerStepValueRow>>(Values.Where(v => stepWordIds.Contains(v.StepWordId)).ToList());

        public Task<IReadOnlyList<SpeakerRow>> GetSpeakersAsync(IReadOnlyCollection<int> ids, CancellationToken token = default)
            => Task.FromResult<IReadOnlyList<SpeakerRow>>(ids.Order().Select(id => new SpeakerRow { Id = id, Key = "k" + id }).ToList());
    }

    private static SpeakerGermanRow German(int verse, int position, int? stepWordId) =>
        new() { HebRefId = 40022000 + verse, Position = position, StepWordId = stepWordId };

    private static SpeakerStepValueRow Value(int id, int? speaker, string? origin, params int[] alternatives) =>
        new() { StepWordId = id, LxxRefId = 40022001, Position = id, SpeakerId = speaker, Origin = origin, AltSpeakerIds = alternatives.Length == 0 ? null : alternatives };

    private static ChapterOriginalWordRow Original(int id, int verse, int position) => new() { Id = id, HebRefId = 40022000 + verse, Position = position };

    private static SpeakerChapterReadService Service(FakeRepository repository, params ChapterOriginalWordRow[] originals)
    {
        var mapping = Substitute.For<IVerseMappingRepository>();
        mapping.GetChapterOriginalWordsAsync(false, 40, 22, Arg.Any<CancellationToken>()).Returns(originals);
        return new SpeakerChapterReadService(repository, mapping);
    }

    [Fact]
    public async Task Ranges_break_at_verses_narrator_words_and_changes_and_speakers_are_listed_by_appearance()
    {
        var repository = new FakeRepository();
        repository.German.AddRange([German(1, 1, 1), German(1, 2, 2), German(1, 3, 3), German(2, 1, 4), German(3, 1, 5)]);
        repository.Values.AddRange([Value(1, null, null), Value(2, 7, "span"), Value(3, 7, "span"), Value(4, 7, "span"), Value(5, 3, "verse", 9)]);

        var response = await Service(repository).GetChapterAsync(40, 22, 200);

        response!.German.Select(r => (r.Verse, r.From, r.To, r.SpeakerId, r.Origin))
            .ShouldBe([(1, 2, 3, 7, "source"), (2, 1, 1, 7, "source"), (3, 1, 1, 3, "filled")]);
        response.German[2].Alternatives.ShouldBe([9]);
        response.German[0].Alternatives.ShouldBeNull();
        response.Speakers.Select(s => s.Id).ShouldBe([7, 3, 9]);
    }

    [Fact]
    public async Task Words_of_the_neighbour_verses_of_other_chapters_are_not_answered()
    {
        var repository = new FakeRepository();
        repository.German.Add(new SpeakerGermanRow { HebRefId = 40021046, Position = 1, StepWordId = 1 });
        repository.Values.Add(Value(1, 7, "span"));

        var response = await Service(repository).GetChapterAsync(40, 22, 200);

        response!.German.ShouldBeEmpty();
        response.Speakers.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_added_word_without_parent_takes_the_original_word_it_names()
    {
        var repository = new FakeRepository();
        var added = German(1, 2, 2);
        added.IsAddedWord = true;
        repository.German.AddRange([German(1, 1, 1), added]);
        repository.Values.AddRange([Value(1, null, null), Value(2, 7, "span")]);

        var response = await Service(repository).GetChapterAsync(40, 22, 200);

        response!.German.Select(r => (r.From, r.To, r.SpeakerId)).ShouldBe([(2, 2, 7)]);
    }

    /// <summary>Roadmap 0041.5g: a mapping row into another verse must not outweigh the word of the verse itself.</summary>
    [Fact]
    public async Task A_link_into_another_verse_counts_only_without_one_in_the_own_verse()
    {
        var repository = new FakeRepository();
        repository.German.AddRange([German(2, 1, 1), German(2, 1, 2), German(2, 2, 1)]);
        repository.Values.AddRange([Value(1, 7, "span"), Value(2, null, null)]);

        var response = await Service(repository, Original(1, 1, 1), Original(2, 2, 2)).GetChapterAsync(40, 22, 200);

        response!.German.Select(r => (r.Verse, r.From, r.To, r.SpeakerId)).ShouldBe([(2, 2, 2, 7)]);
    }

    [Fact]
    public async Task An_added_link_in_the_own_verse_beats_a_direct_link_into_another_verse()
    {
        var repository = new FakeRepository();
        var added = German(2, 1, 2);
        added.IsAddedWord = true;
        repository.German.AddRange([German(2, 1, 1), added]);
        repository.Values.AddRange([Value(1, 7, "span"), Value(2, null, null)]);

        var response = await Service(repository, Original(1, 1, 1), Original(2, 2, 2)).GetChapterAsync(40, 22, 200);

        response!.German.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_added_word_whose_parent_is_no_shown_word_takes_the_original_word_it_names()
    {
        var repository = new FakeRepository();
        var added = German(1, 2, 2);
        added.IsAddedWord = true;
        added.ParentHebRefId = 40030002;
        added.ParentPosition = 12;
        repository.German.AddRange([German(1, 1, 1), added]);
        repository.Values.AddRange([Value(1, null, null), Value(2, 7, "span")]);

        var response = await Service(repository).GetChapterAsync(40, 22, 200);

        response!.German.Select(r => (r.From, r.To, r.SpeakerId)).ShouldBe([(2, 2, 7)]);
    }

    [Fact]
    public async Task Two_original_words_at_one_position_need_the_same_speaker()
    {
        var repository = new FakeRepository();
        repository.Values.AddRange([Value(1, 7, "span"), Value(2, null, null), Value(3, 7, "span"), Value(4, 7, "span")]);

        var response = await Service(repository, Original(1, 1, 1), Original(2, 1, 1), Original(3, 1, 2), Original(4, 1, 2)).GetChapterAsync(40, 22, 200);

        response!.Original.Select(r => (r.Verse, r.From, r.To)).ShouldBe([(1, 2, 2)]);
        // the differing pair is answered word by word; the agreeing one only as a range
        response.OriginalShared!.Select(w => (w.Verse, w.Position, w.Occurrence, w.SpeakerId)).ShouldBe([(1, 1, 0, 7)]);
    }

    [Fact]
    public async Task Without_speaker_data_the_lists_are_empty()
    {
        var repository = new FakeRepository();
        repository.German.Add(German(1, 1, 1));
        repository.Values.Add(Value(1, null, null));

        var response = await Service(repository, Original(1, 1, 1)).GetChapterAsync(40, 22, 200);

        response!.Speakers.ShouldBeEmpty();
        response.German.ShouldBeEmpty();
        response.Original.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(67)]
    public async Task A_book_outside_the_bible_gives_null(int bookId)
    {
        (await Service(new FakeRepository()).GetChapterAsync(bookId, 1, 200)).ShouldBeNull();
    }
}
