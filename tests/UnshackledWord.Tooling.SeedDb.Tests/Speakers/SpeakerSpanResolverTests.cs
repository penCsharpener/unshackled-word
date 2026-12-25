using UnshackledWord.Seeding.Speakers;

namespace UnshackledWord.Tooling.SeedDb.Tests.Speakers;

public class SpeakerSpanResolverTests
{
    private static readonly SpeakerVerse Verse = new(40, 9, 6);

    private static SpeakerListWord Word(int no, int depth, string? clearId = null) =>
        new($"40009006{no:000}1", clearId ?? $"n40009006{no:000}", Verse, no, "a", depth);

    private static SpeakerSpan Span(string start, string end) => new("k", "Jesus", "", start, end, Verse, Verse, Verse, Verse);

    private static readonly SpeakerListWord[] Words =
        [Word(1, 2), Word(2, 1), Word(3, 2, "n"), Word(4, 0), Word(5, 2), Word(6, 2, "nNOCLEARID"), Word(7, 1), Word(8, 2)];

    [Fact]
    public void Both_boundaries_are_found_by_clear_id()
    {
        var (ranges, errors) = SpeakerSpanResolver.Resolve(Words, [Span("n40009006001", "n40009006005")]);

        errors.ShouldBeEmpty();
        (ranges.Single().Start, ranges.Single().End).ShouldBe((0, 4));
    }

    [Fact]
    public void A_missing_start_reaches_back_to_the_border_of_the_quotation()
    {
        var (ranges, _) = SpeakerSpanResolver.Resolve(Words, [Span("n", "n40009006005")]);

        (ranges.Single().Start, ranges.Single().End).ShouldBe((2, 4));
    }

    [Fact]
    public void A_missing_end_reaches_forward_to_the_border_of_the_quotation()
    {
        var (ranges, _) = SpeakerSpanResolver.Resolve(Words, [Span("n40009006005", "nNOCLEARID")]);

        (ranges.Single().Start, ranges.Single().End).ShouldBe((4, 5));
    }

    [Fact]
    public void A_clear_id_no_word_carries_is_looked_up_in_the_id_column()
    {
        // word 6 has no clear id; its id is 40009006006 plus morpheme number 1
        var (ranges, _) = SpeakerSpanResolver.Resolve(Words, [Span("n40009006005", "n40009006006")]);

        ranges.Single().End.ShouldBe(5);
    }

    [Fact]
    public void No_usable_boundary_is_reported()
    {
        var (ranges, errors) = SpeakerSpanResolver.Resolve(Words, [Span("n", "n99")]);

        ranges.ShouldBeEmpty();
        errors.Single().ShouldContain("k");
    }
}
