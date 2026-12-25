using UnshackledWord.Application.Features.Speakers;

namespace UnshackledWord.Application.Tests.Features.Speakers;

/// <summary>Roadmap 0041.4: the rules of 04-reader.md "German words".</summary>
public class SpeakerTextResolverTests
{
    private const int Jesus = 1;
    private const int Peter = 2;

    private static readonly SpeakerValue? Narrator = null;
    private static readonly SpeakerValue J = new(Jesus, [], "source");
    private static readonly SpeakerValue P = new(Peter, [], "source");
    private static readonly SpeakerValue Open = new(null, [], "source");

    private static SpeakerGermanWord Mapped(int position, params SpeakerValue?[] originals) => new(position, originals);
    private static SpeakerGermanWord Unmapped(int position) => new(position, []);
    private static SpeakerGermanWord Added(int position, int verse, int parent) => new(position, [], new SpeakerWordKey(verse, parent));
    private static SpeakerGermanVerse Verse(int hebRefId, params SpeakerGermanWord[] words) => new(hebRefId, words);

    /// <summary>Speaker per word of one verse, 0 = none.</summary>
    private static int[] Speakers(SpeakerGermanVerse[] verses, int hebRefId)
    {
        var result = SpeakerTextResolver.Resolve(verses);
        return verses.Single(v => v.HebRefId == hebRefId).Words
            .Select(w => result.GetValueOrDefault(new SpeakerWordKey(hebRefId, w.Position))?.SpeakerId ?? 0)
            .ToArray();
    }

    [Fact]
    public void Two_speakers_in_one_word_the_majority_decides()
    {
        var verse = Verse(1, Mapped(1, J, P, P), Mapped(2, Narrator, J, J));

        Speakers([verse], 1).ShouldBe([Peter, Jesus]);
    }

    [Fact]
    public void Two_speakers_in_one_word_on_a_tie_the_first_original_word_decides()
    {
        var verse = Verse(1, Mapped(1, J, P), Mapped(2, P, J), Mapped(3, Narrator, J), Mapped(4, J, Narrator));

        Speakers([verse], 1).ShouldBe([Jesus, Peter, 0, Jesus]);
    }

    [Fact]
    public void Alternatives_and_origin_come_from_the_first_word_of_the_winning_speaker()
    {
        var verse = Verse(1, Mapped(1, new SpeakerValue(Jesus, [Peter], "filled"), J));

        var value = SpeakerTextResolver.Resolve([verse])[new SpeakerWordKey(1, 1)];

        value.AlternativeIds.ShouldBe([Peter]);
        value.Origin.ShouldBe("filled");
    }

    [Fact]
    public void An_added_word_takes_the_speaker_of_its_parent_at_the_border_of_a_speech()
    {
        var verse = Verse(1, Mapped(1, Narrator), Added(2, 1, 3), Mapped(3, J));

        Speakers([verse], 1).ShouldBe([0, Jesus, Jesus]);
    }

    [Fact]
    public void An_added_word_follows_a_chain_of_parents_into_another_verse()
    {
        var first = Verse(1, Added(1, 2, 2));
        var second = Verse(2, Mapped(1, J), Added(2, 2, 1));

        Speakers([first, second], 1).ShouldBe([Jesus]);
    }

    [Fact]
    public void An_added_word_with_a_narrator_parent_has_no_speaker_although_its_neighbours_agree()
    {
        var verse = Verse(1, Mapped(1, J), Added(2, 1, 4), Mapped(3, J), Mapped(4, Narrator));

        Speakers([verse], 1)[1].ShouldBe(0);
    }

    [Fact]
    public void An_added_word_with_an_unmapped_parent_takes_the_neighbours()
    {
        var verse = Verse(1, Mapped(1, J), Added(2, 1, 3), Unmapped(3), Mapped(4, J));

        Speakers([verse], 1).ShouldBe([Jesus, Jesus, Jesus, Jesus]);
    }

    [Fact]
    public void Parents_that_point_at_each_other_end_without_speaker()
    {
        var verse = Verse(1, Added(1, 1, 2), Added(2, 1, 1));

        Speakers([verse], 1).ShouldBe([0, 0]);
    }

    [Fact]
    public void A_gap_takes_the_speaker_only_when_both_sides_agree()
    {
        var verse = Verse(1, Mapped(1, J), Unmapped(2), Unmapped(3), Mapped(4, J), Unmapped(5), Mapped(6, P), Unmapped(7), Mapped(8, Narrator));

        Speakers([verse], 1).ShouldBe([Jesus, Jesus, Jesus, Jesus, 0, Peter, 0, 0]);
    }

    [Fact]
    public void An_open_word_has_no_speaker_and_disagrees_with_its_neighbours()
    {
        var verse = Verse(1, Mapped(1, J), Mapped(2, Open), Mapped(3, J), Unmapped(4), Mapped(5, Open), Unmapped(6), Mapped(7, Open));

        Speakers([verse], 1).ShouldBe([Jesus, 0, Jesus, 0, 0, 0, 0]);
    }

    [Fact]
    public void At_the_edge_of_a_verse_the_neighbour_verse_must_agree()
    {
        var before = Verse(1, Mapped(1, Narrator), Mapped(2, J), Unmapped(3));
        var middle = Verse(2, Unmapped(1), Mapped(2, J), Unmapped(3));
        var after = Verse(3, Unmapped(1), Mapped(2, P));

        Speakers([before, middle, after], 2).ShouldBe([Jesus, Jesus, 0]);
    }

    [Fact]
    public void At_the_edge_of_the_book_the_one_neighbour_decides()
    {
        var verse = Verse(1, Unmapped(1), Mapped(2, J), Unmapped(3));

        Speakers([verse], 1).ShouldBe([Jesus, Jesus, Jesus]);
    }

    [Fact]
    public void A_neighbour_verse_without_mapping_disagrees()
    {
        var before = Verse(1, Unmapped(1));
        var verse = Verse(2, Unmapped(1), Mapped(2, J));

        Speakers([before, verse], 2).ShouldBe([0, Jesus]);
    }

    [Fact]
    public void A_verse_without_any_mapping_has_no_speaker()
    {
        var before = Verse(1, Mapped(1, J));
        var verse = Verse(2, Unmapped(1), Unmapped(2));
        var after = Verse(3, Mapped(1, J));

        Speakers([before, verse, after], 2).ShouldBe([0, 0]);
    }

    [Fact]
    public void A_compound_word_counts_the_originals_of_all_its_parts_before_a_parent()
    {
        // the parts of one word arrive as its originals; an added part with a parent does not override them
        var compound = new SpeakerGermanWord(2, [J, J, P], new SpeakerWordKey(1, 3));
        var verse = Verse(1, Mapped(1, Narrator), compound, Mapped(3, Narrator));

        Speakers([verse], 1).ShouldBe([0, Jesus, 0]);
    }
}
