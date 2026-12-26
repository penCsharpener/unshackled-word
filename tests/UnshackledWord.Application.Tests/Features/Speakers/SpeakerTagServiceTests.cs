using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Application.Tests.Features.Speakers;

/// <summary>Roadmap 0041.6: the write rules of own tags, dryRun, stale and their effect on the chapter answer.</summary>
public class SpeakerTagServiceTests
{
    private const int Jesus = 1;
    private const int Nicodemus = 2;

    private sealed class Store : ISpeakerChapterRepository, ISpeakerTagRepository
    {
        public List<SpeakerStepValueRow> Words { get; } = [];
        public List<IReadOnlyList<SpeakerTagChange>> Writes { get; } = [];

        public Task<IReadOnlyList<SpeakerGermanRow>> GetGermanRowsAsync(int bibleBookId, int chapter, int level, CancellationToken token = default)
            => Task.FromResult<IReadOnlyList<SpeakerGermanRow>>(Words
                .Select(w => new SpeakerGermanRow { HebRefId = w.LxxRefId, Position = w.StepWordId, StepWordId = w.StepWordId }).ToList());

        public Task<IReadOnlyList<SpeakerStepValueRow>> GetStepValuesAsync(bool hebrew, IReadOnlyCollection<int> stepWordIds, CancellationToken token = default)
            => Task.FromResult<IReadOnlyList<SpeakerStepValueRow>>(Words.Where(w => stepWordIds.Contains(w.StepWordId)).ToList());

        public Task<IReadOnlyList<SpeakerRow>> GetSpeakersAsync(IReadOnlyCollection<int> ids, CancellationToken token = default)
            => Task.FromResult<IReadOnlyList<SpeakerRow>>(ids.Select(id => new SpeakerRow { Id = id, Key = "k" + id }).ToList());

        public async Task ApplyAsync(SpeakerTagWrite write, IReadOnlyCollection<int> stepWordIds,
            Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan, CancellationToken token = default)
        {
            var changes = plan(await GetStepValuesAsync(write.Hebrew, stepWordIds, token));
            if (changes is not { Count: > 0 })
            {
                return;
            }

            Writes.Add(changes);
            foreach (var change in changes)
            {
                var i = Words.FindIndex(w => w.StepWordId == change.StepWordId);
                Words[i] = Words[i] with { HasTag = change.After is not null, TagSpeakerId = change.After?.SpeakerId, TagWordHash = change.After?.WordHash };
            }
        }

        public Task<bool> SpeakerExistsAsync(int speakerId, CancellationToken token = default) => Task.FromResult(speakerId is Jesus or Nicodemus);
        public Task<IReadOnlyList<SpeakerRow>> SearchAsync(string? query, int limit, CancellationToken token = default) => throw new NotSupportedException();
        public Task<SpeakerRow?> CreateAsync(string nameDe, string nameEn, int userId, CancellationToken token = default) => throw new NotSupportedException();
    }

    private readonly Store _store = new();
    private readonly List<ChapterOriginalWordRow> _originals = [];

    /// <summary>A word of John 3; the id is also its German position.</summary>
    private void Word(int id, int verse, int position, int? speaker, string? origin, short occurrence = 0, int[]? alternatives = null)
    {
        _store.Words.Add(new SpeakerStepValueRow
        {
            StepWordId = id, LxxRefId = 43003000 + verse, Position = position, Occurrence = occurrence, Text = "λόγος" + id,
            SpeakerId = speaker, Origin = origin, AltSpeakerIds = alternatives,
        });
        _originals.Add(new ChapterOriginalWordRow { Id = id, HebRefId = 43003000 + verse, Position = position });
    }

    private (SpeakerTagService Tags, SpeakerChapterReadService Reader) Services()
    {
        var mapping = Substitute.For<IVerseMappingRepository>();
        mapping.GetChapterOriginalWordsAsync(false, 43, 3, Arg.Any<CancellationToken>()).Returns(_originals);
        var reader = new SpeakerChapterReadService(_store, mapping);
        return (new SpeakerTagService(_store, _store, mapping, reader), reader);
    }

    private static T Range<T>(T request, int verseFrom, int from, int verseTo, int to, int? occurrence = null) where T : SpeakerTagRangeRequest
    {
        request.BibleBookId = 43;
        request.Chapter = 3;
        request.From = new SpeakerWordAddress { Verse = verseFrom, Position = from, Occurrence = occurrence };
        request.To = new SpeakerWordAddress { Verse = verseTo, Position = to, Occurrence = occurrence };
        return request;
    }

    private static IEnumerable<(int, int, int, int, string)> Ranges(List<SpeakerRangeResponse> ranges) =>
        ranges.Select(r => (r.Verse, r.From, r.To, r.SpeakerId, r.Origin));

    [Fact]
    public async Task The_narrator_and_a_speaker_replace_the_source_and_reset_restores_it()
    {
        Word(1, 16, 1, Jesus, "span");
        Word(2, 16, 2, Jesus, "span");
        Word(3, 17, 1, Jesus, "span");
        var (tags, reader) = Services();
        var before = await reader.GetChapterAsync(43, 3, 200);
        before!.TagVersion.ShouldBeNull();

        var narrator = await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { Narrator = true }, 16, 1, 16, 2));
        narrator.Chapter!.Original.ShouldHaveSingleItem().Verse.ShouldBe(17);
        narrator.Chapter.German.ShouldHaveSingleItem().Verse.ShouldBe(17);
        narrator.Chapter.TagVersion.ShouldNotBeNull();

        var other = await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = Nicodemus, TagVersion = narrator.Chapter.TagVersion }, 17, 1, 17, 1));
        Ranges(other.Chapter!.Original).ShouldBe([(17, 1, 1, Nicodemus, "own")]);

        var reset = await tags.ResetAsync(5, Range(new ResetSpeakerTagsRequest { TagVersion = other.Chapter.TagVersion }, 16, 1, 17, 1));
        Ranges(reset.Chapter!.Original).ShouldBe(Ranges(before.Original));
        Ranges(reset.Chapter.German).ShouldBe(Ranges(before.German));
        reset.Chapter.TagVersion.ShouldBeNull();
    }

    [Fact]
    public async Task The_speaker_of_the_source_is_stored_only_where_the_source_is_uncertain()
    {
        Word(1, 16, 1, Jesus, "span");
        Word(2, 16, 2, null, null);
        Word(3, 16, 3, Jesus, "span", alternatives: [Nicodemus]);
        Word(4, 16, 4, null, "open");
        var (tags, _) = Services();

        await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = Jesus }, 16, 1, 16, 1));
        await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { Narrator = true }, 16, 2, 16, 2));
        _store.Writes.ShouldBeEmpty();

        var settled = await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = Jesus }, 16, 3, 16, 3));
        settled.Chapter!.Original.Single(r => r.From == 3).Alternatives.ShouldBeNull();
        await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { Narrator = true, TagVersion = settled.Chapter.TagVersion }, 16, 4, 16, 4));
        _store.Words.Where(w => w.HasTag).Select(w => w.StepWordId).ShouldBe([3, 4]);
    }

    [Fact]
    public async Task Setting_the_speaker_of_the_source_over_an_own_tag_removes_the_tag()
    {
        Word(1, 16, 1, Jesus, "span");
        var (tags, _) = Services();
        var own = await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = Nicodemus }, 16, 1, 16, 1));

        var back = await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = Jesus, TagVersion = own.Chapter!.TagVersion }, 16, 1, 16, 1));

        _store.Words[0].HasTag.ShouldBeFalse();
        Ranges(back.Chapter!.Original).ShouldBe([(16, 1, 1, Jesus, "source")]);
    }

    [Fact]
    public async Task A_dry_run_writes_nothing_and_a_changed_passage_is_refused()
    {
        Word(1, 16, 1, Jesus, "span");
        var (tags, _) = Services();

        var preview = await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = Nicodemus, DryRun = true }, 16, 1, 16, 1));
        Ranges(preview.Chapter!.German).ShouldBe([(16, 1, 1, Nicodemus, "own")]);
        preview.Chapter.TagVersion.ShouldBeNull();
        _store.Writes.ShouldBeEmpty();

        await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = Nicodemus }, 16, 1, 16, 1));
        var stale = await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { Narrator = true }, 16, 1, 16, 1));
        var staleReset = await tags.ResetAsync(5, Range(new ResetSpeakerTagsRequest { TagVersion = "old" }, 16, 1, 16, 1));

        stale.Status.ShouldBe(SpeakerTagStatus.Stale);
        staleReset.Status.ShouldBe(SpeakerTagStatus.Stale);
        _store.Writes.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Two_words_at_one_position_are_tagged_separately()
    {
        Word(1, 16, 1, null, null);
        Word(2, 16, 1, null, null, occurrence: 1);
        var (tags, _) = Services();

        var second = await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = Jesus }, 16, 1, 16, 1, occurrence: 1));
        _store.Writes.Single().Select(c => (c.StepWordId, c.Occurrence)).ShouldBe([(2, (short)1)]);

        await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = Nicodemus, TagVersion = second.Chapter!.TagVersion }, 16, 1, 16, 1));
        _store.Words.Select(w => w.TagSpeakerId).ShouldBe([Nicodemus, Nicodemus]);
    }

    [Theory]
    [InlineData(16, 9, 16, 9, SpeakerTagStatus.NotFound)]
    [InlineData(16, 2, 16, 1, SpeakerTagStatus.BadRequest)]
    public async Task Unknown_words_and_reversed_ranges_are_refused(int v1, int p1, int v2, int p2, SpeakerTagStatus expected)
    {
        Word(1, 16, 1, null, null);
        Word(2, 16, 2, null, null);
        var (tags, _) = Services();

        (await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { Narrator = true }, v1, p1, v2, p2))).Status.ShouldBe(expected);
        (await tags.SaveAsync(5, Range(new SaveSpeakerTagsRequest { SpeakerId = 99 }, 16, 1, 16, 1))).Status.ShouldBe(SpeakerTagStatus.BadRequest);
    }

    [Fact]
    public async Task A_tag_whose_word_changed_is_not_applied()
    {
        Word(1, 16, 1, Jesus, "span");
        _store.Words[0] = _store.Words[0] with { HasTag = true, TagSpeakerId = Nicodemus, TagWordHash = SourceKey.Hash("ἄλλος") };

        var chapter = await Services().Reader.GetChapterAsync(43, 3, 200);

        Ranges(chapter!.Original).ShouldBe([(16, 1, 1, Jesus, "source")]);
    }

    [Fact]
    public void Keys_are_slugs_of_the_english_name_and_unique()
    {
        SpeakerKey.From("Zoë, the “Tester” (old)", "x").ShouldBe("zoe-the-tester-old");
        SpeakerKey.From("—", "Jünger").ShouldBe("junger");
        SpeakerKey.Unique("a", new HashSet<string> { "a", "a-2" }).ShouldBe("a-3");
    }
}
