using NSubstitute;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Tests.Features.ColorLayers;

/// <summary>Roadmap 0044.4: the chapter answer and the write of a reader tag.</summary>
public class ColorChapterServiceTests
{
    private const int Verse2 = 1001002;

    private readonly IColorLayerRepository _layers = Substitute.For<IColorLayerRepository>();
    private readonly IColorSpanRepository _spans = Substitute.For<IColorSpanRepository>();
    private readonly ISpeakerChapterRepository _words = Substitute.For<ISpeakerChapterRepository>();
    private readonly IVerseMappingRepository _originals = Substitute.For<IVerseMappingRepository>();
    private readonly IColorBulkTagRepository _rules = Substitute.For<IColorBulkTagRepository>();
    private static readonly ColorLayerViewer Creator = new(5, false);

    public ColorChapterServiceTests()
    {
        _rules.ListAsync(1, Arg.Any<CancellationToken>()).Returns([]);
        _layers.ListAsync(Arg.Any<ColorLayerViewer>(), 1, Arg.Any<CancellationToken>()).Returns([new ColorLayerRecord { Id = 1, CreatorUserId = 5 }]);
        // "Und die Erde": one Hebrew word for three German words; "war": two Hebrew words share position 2
        _words.GetGermanRowsAsync(1, 1, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
        [
            German(1, "Und", 100), German(2, "die", 100), German(3, "Erde", 100), German(4, "war", 101),
        ]);
        _originals.GetChapterOriginalWordsAsync(true, 1, 1, Arg.Any<CancellationToken>()).Returns([Original(100, 1), Original(101, 2), Original(102, 2)]);
        _words.GetStepValuesAsync(true, Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns(
        [
            Step(100, 1, 0, "a"), Step(101, 2, 0, "b"), Step(102, 2, 1, "c"),
        ]);
    }

    private static SpeakerGermanRow German(int position, string text, int step) =>
        new() { HebRefId = Verse2, Position = position, BasePosition = position, Text = text, StepWordId = step };

    private static ChapterOriginalWordRow Original(int id, int position) => new() { Id = id, HebRefId = Verse2, Position = position };

    private static SpeakerStepValueRow Step(int id, int position, short occurrence, string text) =>
        new() { StepWordId = id, LxxRefId = 7, Position = position, Occurrence = occurrence, Text = text };

    private void Stored(params ColorSpanRecord[] spans) => _spans.ListAsync(1, 1, 1, Arg.Any<CancellationToken>()).Returns(spans);

    private static ColorSpanWordRow Word(int position, string text, short occurrence = 0) =>
        new() { LxxRefId = 7, Position = position, Occurrence = occurrence, WordHash = SourceKey.Hash(text) };

    [Fact]
    public async Task The_answer_has_only_the_corrected_German_word_and_the_whole_Hebrew_word()
    {
        Stored(new ColorSpanRecord
        {
            Id = 12, StyleId = 3, Words = [Word(1, "a"), Word(2, "c", 1)],
            German =
            [
                new ColorSpanGermanRow { HebRefId = Verse2, PositionInVerse = 1, Added = false, WordHash = SourceKey.Hash("Und") },
                new ColorSpanGermanRow { HebRefId = Verse2, PositionInVerse = 2, Added = false, WordHash = SourceKey.Hash("die") },
            ],
        });

        var tag = (await new ColorChapterService(_layers, _spans, _words, _originals, _rules).GetAsync(Creator, 1, 1, 1, 200, TestContext.Current.CancellationToken))!
            .Tags.ShouldHaveSingleItem();

        tag.Id.ShouldBe("s12");
        tag.German.Select(r => (r.Verse, r.From, r.To)).ShouldBe([(2, 3, 3)]);
        // position 2 has two words of which one is tagged: it is no range
        tag.Original.Select(r => (r.Verse, r.From, r.To)).ShouldBe([(2, 1, 1)]);
        tag.OriginalShared!.Select(s => (s.Verse, s.Position, s.Occurrence)).ShouldBe([(2, 2, 1)]);
    }

    [Fact]
    public async Task A_tag_survives_a_STEP_import_that_gives_the_words_new_row_ids()
    {
        Stored(new ColorSpanRecord { Id = 1, Words = [Word(1, "a")] });
        _words.GetGermanRowsAsync(1, 1, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([German(3, "Erde", 900)]);
        _originals.GetChapterOriginalWordsAsync(true, 1, 1, Arg.Any<CancellationToken>()).Returns([Original(900, 1)]);
        _words.GetStepValuesAsync(true, Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns([Step(900, 1, 0, "a")]);

        var tags = (await new ColorChapterService(_layers, _spans, _words, _originals, _rules).GetAsync(Creator, 1, 1, 1, 200, TestContext.Current.CancellationToken))!.Tags;

        tags.ShouldHaveSingleItem().German.Select(r => (r.From, r.To)).ShouldBe([(3, 3)]);
    }

    [Fact]
    public async Task Rows_whose_hash_no_longer_matches_are_not_applied()
    {
        Stored(
            new ColorSpanRecord
            {
                Id = 1, Words = [Word(1, "a")],
                German = [new ColorSpanGermanRow { HebRefId = Verse2, PositionInVerse = 1, Added = false, WordHash = SourceKey.Hash("Aber") }],
            },
            new ColorSpanRecord { Id = 2, Words = [Word(1, "changed")] });

        var tags = (await new ColorChapterService(_layers, _spans, _words, _originals, _rules).GetAsync(Creator, 1, 1, 1, 200, TestContext.Current.CancellationToken))!.Tags;

        tags.ShouldHaveSingleItem().German.Select(r => (r.From, r.To)).ShouldBe([(1, 3)]);
    }

    [Fact]
    public async Task A_new_tag_stores_the_source_word_and_the_corrections_computed_on_the_server()
    {
        ColorSpanValues? stored = null;
        _spans.CreateAsync(5, 1, Arg.Do<ColorSpanValues>(v => stored = v), Arg.Any<CancellationToken>()).Returns(ColorWriteResult.Ok(1));
        _spans.ListAsync(1, 1, 1, Arg.Any<CancellationToken>()).Returns([]);

        var result = await new ColorChapterService(_layers, _spans, _words, _originals, _rules).CreateAsync(Creator, Request(3), TestContext.Current.CancellationToken);

        result.Status.ShouldBe(ColorWriteStatus.Ok);
        result.Error.ShouldBeNull();
        stored!.Words.Select(w => (w.LxxRefId, w.Position, w.WordHash)).ShouldBe([(7, 1, SourceKey.Hash("a"))]);
        stored.German.Select(g => (g.PositionInVerse, g.Added, g.WordHash)).ShouldBe([(1, false, SourceKey.Hash("Und")), (2, false, SourceKey.Hash("die"))]);
    }

    [Fact]
    public async Task An_unknown_position_and_another_user_are_refused_without_a_write()
    {
        var service = new ColorChapterService(_layers, _spans, _words, _originals, _rules);

        (await service.CreateAsync(Creator, Request(9), TestContext.Current.CancellationToken)).Error.ShouldBe(ColorChapterService.UnknownWord);
        (await service.CreateAsync(new ColorLayerViewer(6, true), Request(3), TestContext.Current.CancellationToken)).Status.ShouldBe(ColorWriteStatus.Forbidden);

        await _spans.DidNotReceiveWithAnyArgs().CreateAsync(default, default, default!, default);
    }

    private static CreateColorSpanRequest Request(int position) =>
        new() { Id = 1, StyleId = 3, BibleBookId = 1, Chapter = 1, Verses = [new ColorSpanVerse { Verse = 2, Positions = [position] }] };

    [Fact]
    public async Task Rules_colour_each_source_word_by_itself_and_key_hits_come_before_class_hits()
    {
        _spans.ListAsync(1, 1, 1, Arg.Any<CancellationToken>()).Returns([]);
        _rules.ListAsync(1, Arg.Any<CancellationToken>()).Returns(
        [
            new ColorBulkTagRecord { Id = 4, StyleId = 2, WordClasses = ["cardinal"] },
            new ColorBulkTagRecord { Id = 5, StyleId = 3, Keys = ["H0001"] },
        ]);
        _rules.GetSourceWordsByIdAsync(true, Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new ColorSourceWordRow { StepWordId = 100, Strongs = "H0001" }, new ColorSourceWordRow { StepWordId = 101, Strongs = "H8147" },
        ]);
        _rules.GetMorphologyAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
        [
            new ColorGermanTextRow { HebRefId = Verse2, Position = 1, Stts = "KON" },
            new ColorGermanTextRow { HebRefId = Verse2, Position = 2, Stts = "ART" },
            new ColorGermanTextRow { HebRefId = Verse2, Position = 3, Stts = "NN" },
        ]);

        var tags = (await new ColorChapterService(_layers, _spans, _words, _originals, _rules).GetAsync(Creator, 1, 1, 1, 200, TestContext.Current.CancellationToken))!.Tags;

        tags.Select(t => (t.Id, t.ByClass)).ShouldBe([("b5", null), ("b4", true)]);
        tags[0].German.Select(r => (r.From, r.To)).ShouldBe([(3, 3)]);
        tags[1].German.Select(r => (r.From, r.To)).ShouldBe([(4, 4)]);
        tags[1].OriginalShared!.Select(w => (w.Position, w.Occurrence)).ShouldBe([(2, 0)]);

        var service = new ColorChapterService(_layers, _spans, _words, _originals, _rules);
        var request = new GetColorRuleWordRequest { Id = 1, TagId = 5, BibleBookId = 1, Chapter = 1, Verse = Verse2 % 1000, Position = 3, Level = 200 };
        (await service.RuleWordAsync(Creator, request, TestContext.Current.CancellationToken))!.Occurrences.Count.ShouldBe(1);
        request.Position = 4; // the word of the other rule
        (await service.RuleWordAsync(Creator, request, TestContext.Current.CancellationToken))!.Occurrences.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_list_of_a_layer_names_reference_and_German_words_by_book_and_chapter()
    {
        _spans.ListLayerAsync(1, Arg.Any<CancellationToken>()).Returns(
        [
            new ColorSpanRecord { Id = 4, StyleId = 3, BibleBookId = 1, Chapter = 1, Words = [Word(1, "a")] },
        ]);
        _rules.GetSourceWordsOfVersesAsync(true, Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns([new ColorSourceWordRow { LxxRefId = 7, Position = 1, Text = "a" }]);

        var list = (await Service().ListSpansAsync(Creator, new ListColorSpansRequest { Id = 1 }, TestContext.Current.CancellationToken))!;

        list.Total.ShouldBe(1);
        list.StaleSpans.ShouldBe(0);
        var item = list.Items.ShouldHaveSingleItem();
        (item.SpanId, item.StyleId, item.Text, item.Stale).ShouldBe((4, 3, "Und die Erde", false));
        item.German.Select(r => (r.Verse, r.From, r.To)).ShouldBe([(2, 1, 3)]);
    }

    [Fact]
    public async Task The_list_counts_tags_and_exceptions_whose_word_no_longer_matches()
    {
        _spans.ListLayerAsync(1, Arg.Any<CancellationToken>()).Returns(
        [
            new ColorSpanRecord { Id = 1, BibleBookId = 1, Chapter = 1, Words = [Word(1, "a")] },
            new ColorSpanRecord { Id = 2, BibleBookId = 1, Chapter = 1, Words = [Word(1, "changed")] },
        ]);
        _rules.ListAsync(1, Arg.Any<CancellationToken>()).Returns(
        [
            new ColorBulkTagRecord { Id = 9, Exceptions = [new ColorExceptionRow { BulkTagId = 9, LxxRefId = 1001002, Position = 3, WordHash = SourceKey.Hash("gone") }] },
        ]);
        _rules.GetSourceWordsOfVersesAsync(true, Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(
            [
                new ColorSourceWordRow { LxxRefId = 7, Position = 1, Text = "a" },
                // the reader counts this verse as 2,1
                new ColorSourceWordRow { LxxRefId = 1001002, HebRefId = 1002001, Position = 3, Text = "new" },
            ]);

        var list = (await Service().ListSpansAsync(Creator, new ListColorSpansRequest { Id = 1 }, TestContext.Current.CancellationToken))!;

        (list.StaleSpans, list.StaleExceptions).ShouldBe((1, 1));
        list.Stale.Select(x => (x.SpanId, x.BulkTagId, x.Chapter, x.Verse)).ShouldBe([(2, null, 1, 7), (null, 9, 2, 1)]);
        list.Items.Select(i => (i.SpanId, i.Stale)).ShouldBe([(1, false), (2, true)]);
    }

    [Fact]
    public async Task A_layer_the_viewer_may_not_see_has_no_list()
    {
        _layers.ListAsync(Arg.Any<ColorLayerViewer>(), 2, Arg.Any<CancellationToken>()).Returns([]);

        (await Service().ListSpansAsync(Creator, new ListColorSpansRequest { Id = 2 }, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    private ColorChapterService Service() => new(_layers, _spans, _words, _originals, _rules);
}
