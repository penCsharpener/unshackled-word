using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Domain.WebApi.Elberfelder.GetWordDetail;
using UnshackledWord.Domain.WebApi.Lxx;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Tests.Features.Lxx;

public class LxxEquivalentResolverTests
{
    private readonly ILxxEquivalentReadRepository _repository = Substitute.For<ILxxEquivalentReadRepository>();

    private static LxxEquivalentTokenRow Token(int stepWordId, string original, string form, string? strongs = null, int? lxxWordId = null, string? confirmedStrongs = null,
        bool taken = false) => new()
    {
        StepWordId = stepWordId, Original = original, Form = form, Strongs = strongs, LxxWordId = lxxWordId, ConfirmedStrongs = confirmedStrongs,
        LxxWordHasConfirmedLink = taken, BibleBookId = 19, Chapter = 9, Verse = 22, Subverse = 0, ReaderHebRefId = 19010001,
    };

    private static LxxConfirmedLinkRow Link(int stepWordId, int lxxWordId, string greek, string? strongs = null, string textForm = "") => new()
    {
        StepWordId = stepWordId, LxxWordId = lxxWordId, Greek = greek, ConfirmedStrongs = strongs, TextForm = textForm,
        BibleBookId = 1, Chapter = 1, Verse = 1, Subverse = 0, ReaderHebRefId = 1001001,
    };

    [Fact]
    public void Macula_gives_one_item_per_morpheme_with_its_rahlfs_reference()
    {
        var lxx = LxxEquivalentResolver.Resolve(new LxxEquivalentRows([Token(1, "בְּ", "ἐν", "G1722"), Token(1, "רֵאשִׁית", "ἀρχῇ", "G0746", 7)], []))[1];

        lxx.Source.ShouldBe("macula");
        lxx.Items.Select(i => (i.Original, i.Greek, i.Strongs, i.LxxWordId)).ShouldBe([("בְּ", "ἐν", "G1722", null), ("רֵאשִׁית", "ἀρχῇ", "G0746", 7)]);
        lxx.Items.ShouldAllBe(i => i.Ref == "Psa.9:22" && i.RefDiffers == true);
    }

    [Fact]
    public void A_confirmed_link_of_the_hebrew_word_replaces_macula_and_loses_its_punctuation()
    {
        var lxx = LxxEquivalentResolver.Resolve(new LxxEquivalentRows([Token(1, "אָרֶץ", "οὐρανὸν", "G3772", 6)], [Link(1, 9, "τὴν", "G3588"), Link(1, 10, "γῆν.")]))[1];

        lxx.Source.ShouldBe("confirmed");
        lxx.Items.Select(i => (i.Original, i.Greek, i.Strongs, i.LxxWordId)).ShouldBe([(null, "τὴν", "G3588", 9), (null, "γῆν", null, 10)]);
        lxx.Items.ShouldAllBe(i => i.Ref == "Gen.1:1" && i.RefDiffers == null);
    }

    [Fact]
    public void A_confirmed_link_of_the_greek_word_drops_macula_for_another_hebrew_word()
        => LxxEquivalentResolver.Resolve(new LxxEquivalentRows([Token(1, "x", "γῆν", "G1093", 10, taken: true)], [])).ShouldBeEmpty();

    [Fact]
    public void A_confirmed_tag_replaces_the_strongs_number_of_macula()
        => LxxEquivalentResolver.Resolve(new LxxEquivalentRows([Token(1, "x", "γῆν", "G1", 10, "G1093G")], []))[1].Items.Single().Strongs.ShouldBe("G1093G");

    [Fact]
    public void Daniel_shows_the_old_greek_of_links_in_both_text_forms()
        => LxxEquivalentResolver.Resolve(new LxxEquivalentRows([], [Link(1, 1, "ἐν", textForm: "og"), Link(1, 2, "ἐν", textForm: "th")]))[1]
            .Items.Single().LxxWordId.ShouldBe(1);

    [Fact]
    public async Task Greek_readings_cost_no_query_and_a_hebrew_word_without_a_result_stays_silent()
    {
        var greek = new GetWordDetailResponse { Readings = [new OriginalReadingResponse { StepWordId = 1, Language = "greek" }] };
        await new LxxEquivalentResolver(_repository).AddToAsync(greek, TestContext.Current.CancellationToken);
        _repository.ReceivedCalls().ShouldBeEmpty();
        greek.Readings[0].Lxx.ShouldBeNull();

        _repository.GetByStepWordIdsAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns(new LxxEquivalentRows([Token(2, "x", "ἐν")], []));
        var hebrew = new GetWordDetailResponse
        {
            Readings = [new OriginalReadingResponse { StepWordId = 1, Language = "hebrew" }, new OriginalReadingResponse { StepWordId = 2, Language = "aramaic" }],
        };
        await new LxxEquivalentResolver(_repository).AddToAsync(hebrew, TestContext.Current.CancellationToken);
        hebrew.Readings[0].Lxx.ShouldBeNull();
        hebrew.Readings[1].Lxx.ShouldNotBeNull();
    }

    [Fact]
    public async Task Chapter_words_get_their_macula_links_unless_either_word_has_a_confirmed_one()
    {
        LxxWordResponse[] words = [new() { Id = 1 }, new() { Id = 2 }, new() { Id = 3, HebrewWordIds = [30] }, new() { Id = 4 }, new() { Id = 5 }];
        var chapter = new GetLxxChapterResponse { Verses = [new LxxElbVerseResponse { Units = [new LxxUnitResponse { Words = [.. words] }] }] };
        _repository.GetMaculaLinksAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new LxxMaculaLinkRow { LxxWordId = 1, StepWordId = 10 },
            new LxxMaculaLinkRow { LxxWordId = 2, StepWordId = 10 },
            new LxxMaculaLinkRow { LxxWordId = 2, StepWordId = 11 },
            new LxxMaculaLinkRow { LxxWordId = 3, StepWordId = 31, LxxWordHasConfirmedLink = true },
            new LxxMaculaLinkRow { LxxWordId = 4, StepWordId = 30, HebrewWordHasConfirmedLink = true },
        ]);

        await new LxxEquivalentResolver(_repository).AddToAsync(chapter, TestContext.Current.CancellationToken);

        words.Select(w => w.MaculaHebrewWordIds).ShouldBe([[10], [10, 11], null, null, null]);
        words[2].HebrewWordIds.ShouldBe([30]);
    }

    [Fact]
    public async Task Review_words_show_macula_beside_confirmed_links_and_flag_only_a_missing_hebrew_word()
    {
        LxxReviewWordResponse[] words =
        [
            new() { Id = 1, HebrewWordIds = [10], LinksConfirmed = true },
            new() { Id = 2, HebrewWordIds = [10, 11], LinksConfirmed = true },
            new() { Id = 3, HebrewWordIds = [10], LinksConfirmed = true },
            new() { Id = 4, HebrewWordIds = [10], LinksConfirmed = false },
            new() { Id = 5 },
            new() { Id = 6, HebrewWordIds = [10], LinksConfirmed = true },
        ];
        var chapter = new LxxReviewChapterResponse { Units = [new LxxReviewUnitResponse { Words = [.. words] }] };
        _repository.GetMaculaLinksAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns(
        [
            .. new[] { (1, 10), (2, 11), (3, 12), (4, 12), (5, 12) }.Select(l => new LxxMaculaLinkRow
            {
                LxxWordId = l.Item1, StepWordId = l.Item2, LxxWordHasConfirmedLink = true, HebrewWordHasConfirmedLink = true,
            }),
        ]);

        await new LxxEquivalentResolver(_repository).AddToAsync(chapter, TestContext.Current.CancellationToken);

        words.Select(w => w.MaculaHebrewWordIds).ShouldBe([[10], [11], [12], [12], [12], null]);
        // agrees, one of two links agrees, differs, only proposed links, no links, MACULA has nothing certain
        words.Select(w => w.DiffersFromMacula).ShouldBe([null, null, true, null, null, null]);
        words[2].HebrewWordIds.ShouldBe([10]);
    }
}
