using UnshackledWord.Seeding.Derived;

namespace UnshackledWord.Tooling.SeedDb.Tests.Seeding;

public class StrongsLinkBuilderTests
{
    private static StrongsLexiconRow Greek(int id, int number, string? extra = null, string? lexicon = null) =>
        new(id, 2, number, extra, "x", "x", lexicon);

    private static StrongsLexiconRow Hebrew(int id, int number, string pointed, string? lexicon = null, int language = 0) =>
        new(id, language, number, null, pointed, StrongsLinkBuilder.Consonants(pointed), lexicon);

    [Fact]
    public void The_also_named_line_of_a_Hebrew_entry_links_the_Greek_entry()
    {
        var links = StrongsLinkBuilder.Build(
        [
            Greek(1, 4670),
            Hebrew(2, 5467, "סְדֹם", "Sodom = \"burning\"<br> a city<BR>Also named: <i>Sodoma</i> (Σόδομα \"Sodom\" G4670)"),
        ]);

        links.ShouldBe([new StrongsLink(1, 2, StrongsLinkBuilder.HebrewText)]);
    }

    [Fact]
    public void The_Heb_mention_of_a_Greek_entry_links_the_Hebrew_entry_and_both_readings_merge()
    {
        var links = StrongsLinkBuilder.Build(
        [
            Greek(1, 4670, lexicon: "<b>Σόδομα</b> (Heb. סְדֹם), <BR /> Sodom"),
            Hebrew(2, 5467, "סְדֹם", "Also named: <i>Sodoma</i> (Σόδομα \"Sodom\" G4670)"),
            Greek(3, 1116, lexicon: "<b>Γόμορρα</b> (Heb. עֲמֹרָה)"),
            Hebrew(4, 6017, "עֲמֹרָה"),
        ]);

        links.ShouldBe([new StrongsLink(1, 2, StrongsLinkBuilder.Both), new StrongsLink(3, 4, StrongsLinkBuilder.GreekText)]);
    }

    [Fact]
    public void A_letter_after_the_number_selects_the_extra_and_a_bare_number_prefers_entries_without_one()
    {
        var links = StrongsLinkBuilder.Build(
        [
            Greek(1, 39, "A"),
            Greek(2, 39, "B"),
            Greek(3, 40),
            Greek(4, 40, "A"),
            Hebrew(5, 6944, "קֹדֶשׁ", "Also named: <i>hagion</i> (ἅγιον \"Holy Place\" G0039A), <i>x</i> (ἅγιον \"x\" G0040)"),
        ]);

        links.Select(l => l.GreekLexiconId).ShouldBe([1, 3]);
    }

    [Fact]
    public void An_ambiguous_spelling_is_narrowed_by_the_vowel_points_and_skipped_when_it_stays_ambiguous()
    {
        var links = StrongsLinkBuilder.Build(
        [
            Greek(1, 1, lexicon: "(Heb. דָּוִד)"),
            Hebrew(2, 10, "דָּוִד"),
            Hebrew(3, 11, "דּוֹד"),
            Greek(4, 2, lexicon: "(Heb. כִּישׁ)"),
            Hebrew(5, 12, "כִּישׁ"),
            Hebrew(6, 13, "כִּישׁ"),
        ]);

        links.ShouldBe([new StrongsLink(1, 2, StrongsLinkBuilder.GreekText)]);
    }

    [Fact]
    public void An_Aramaic_entry_counts_as_Hebrew_and_unrelated_text_gives_no_link()
    {
        var links = StrongsLinkBuilder.Build(
        [
            Greek(1, 5, lexicon: "(Heb. אָמֵן)"),
            Hebrew(2, 543, "אָמֵן", language: 1),
            Greek(3, 6, lexicon: "[in LXX for H7725 hi.] see Heb. 4:3"),
        ]);

        links.ShouldBe([new StrongsLink(1, 2, StrongsLinkBuilder.GreekText)]);
    }
}
