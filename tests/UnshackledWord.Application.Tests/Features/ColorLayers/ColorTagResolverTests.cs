using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Speakers;

namespace UnshackledWord.Application.Tests.Features.ColorLayers;

/// <summary>Roadmap 0044.4: the projection rules of docs/roadmaps/0044-color-coding/03-span-investigation.md.</summary>
public class ColorTagResolverTests
{
    private static SpeakerWordKey Key(int position, int verse = 1) => new(1001000 + verse, position);

    private static ColorGermanWord Word(int position, params int[] links) => new(Key(position), position, links);

    private static ColorGermanWord Added(int position, int parent, int verse = 1) => new(Key(position, verse), position, [], Key(parent, verse));

    private static List<int> Positions(IEnumerable<SpeakerWordKey> keys) => keys.OrderBy(k => k.HebRefId).ThenBy(k => k.Position).Select(k => k.Position).ToList();

    [Fact]
    public void Linked_words_are_coloured_and_a_word_linked_elsewhere_stays_between_them()
    {
        ColorGermanWord[] words = [Word(1, 10), Word(2, 99), Word(3, 11, 12)];

        Positions(ColorTagResolver.German(words, new HashSet<int> { 10, 12 })).ShouldBe([1, 3]);
    }

    [Fact]
    public void An_added_word_takes_the_colour_of_its_parent_also_over_another_added_word()
    {
        ColorGermanWord[] words = [Added(1, 2), Added(2, 3), Word(3, 10), Added(4, 5), Word(5, 99)];

        Positions(ColorTagResolver.German(words, new HashSet<int> { 10 })).ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void Words_without_link_and_parent_are_filled_only_between_two_coloured_words()
    {
        ColorGermanWord[] words = [Word(1), Word(2, 10), Word(3), Word(4), Word(5, 11), Word(6), Word(7, 99), Word(8)];

        Positions(ColorTagResolver.German(words, new HashSet<int> { 10, 11 })).ShouldBe([2, 3, 4, 5]);
    }

    [Fact]
    public void Filling_works_over_a_verse_border()
    {
        ColorGermanWord[] words = [Word(1, 10), new(Key(2), 2, []), new(Key(1, 2), 1, []), new(Key(2, 2), 2, [11])];

        ColorTagResolver.German(words, new HashSet<int> { 10, 11 }).Count.ShouldBe(4);
    }

    [Fact]
    public void Corrections_win_and_reach_a_revision_through_the_base_position()
    {
        ColorGermanWord[] words =
        [
            new(Key(1), 2, [10]),       // base word 2 at another position
            new(Key(2), null, [10]),    // only in the revision: the links alone
            new(Key(3), 7, [99]),
        ];
        var corrections = new Dictionary<SpeakerWordKey, bool> { [Key(2)] = false, [Key(7)] = true };

        Positions(ColorTagResolver.German(words, new HashSet<int> { 10 }, corrections)).ShouldBe([2, 3]);
    }

    [Fact]
    public void The_original_fills_only_words_no_German_word_is_linked_to()
    {
        // 2 is an article without link, 4 a word linked to other German words, 6 has a neighbour on one side only
        var coloured = ColorTagResolver.Original([1, 2, 3, 4, 5, 6], new HashSet<int> { 1, 3, 4, 5 }, new HashSet<int> { 1, 3, 5 });

        coloured.Order().ShouldBe([1, 2, 3, 5]);
    }

    [Fact]
    public void Selecting_only_an_added_word_stores_the_parents_source_and_leaves_the_parent_out()
    {
        ColorGermanWord[] words = [Added(1, 2), Word(2, 10)];

        var encoding = ColorTagResolver.Encode(words, words, new HashSet<SpeakerWordKey> { Key(1) }, new HashSet<int> { 10 })!;

        encoding.Source.ShouldBe([10]);
        encoding.Corrections.ShouldBe(new Dictionary<SpeakerWordKey, bool> { [Key(2)] = false });
    }

    [Fact]
    public void A_selection_without_source_word_is_refused()
    {
        ColorGermanWord[] words = [Word(1), Word(2, 10), Word(3, 500)];

        ColorTagResolver.Encode(words, words, new HashSet<SpeakerWordKey> { Key(1) }, new HashSet<int> { 10 }).ShouldBeNull();
        // a link to a word of another chapter is nothing to store
        ColorTagResolver.Encode(words, words, new HashSet<SpeakerWordKey> { Key(3) }, new HashSet<int> { 10 }).ShouldBeNull();
    }

    [Fact]
    public void Base_words_the_revision_does_not_offer_get_no_correction()
    {
        ColorGermanWord[] baseWords = [Word(1, 10), Word(2, 10)];
        ColorGermanWord[] shown = [new(Key(1), 1, [10])];

        var encoding = ColorTagResolver.Encode(baseWords, shown, new HashSet<SpeakerWordKey> { Key(1) }, new HashSet<int> { 10 })!;

        encoding.Corrections.ShouldBeEmpty();
    }

    [Fact]
    public void Every_selection_with_a_source_word_comes_back_exactly()
    {
        var random = new Random(44);
        for (var run = 0; run < 2000; run++)
        {
            var count = random.Next(1, 12);
            var words = Enumerable.Range(1, count).Select(position => random.Next(5) switch
            {
                0 => Word(position),
                1 => Added(position, random.Next(1, count + 1)),
                _ => Word(position, random.Next(1, 8)),
            }).ToList();
            var selected = words.Where(_ => random.Next(2) == 0).Select(w => w.Key).ToHashSet();

            if (ColorTagResolver.Encode(words, words, selected, Enumerable.Range(1, 7).ToHashSet()) is { } encoding)
            {
                ColorTagResolver.German(words, encoding.Source, encoding.Corrections).SetEquals(selected).ShouldBeTrue($"run {run}");
            }
        }
    }
}
