using UnshackledWord.Application.Features.Books;

namespace UnshackledWord.Application.Tests.Features.Books;

/// <summary>Roadmap 0047.4: page range and state of a reading.</summary>
public class ReadingRulesTests
{
    private static readonly PageRange Book = new(1, 336);
    private static readonly DateOnly Earlier = new(2026, 12, 1);
    private static readonly DateOnly Today = new(2027, 1, 1);

    [Theory]
    [InlineData(null, null, 1, 336)]
    [InlineData(null, 310, 1, 310)]
    [InlineData(5, null, 5, 336)]
    [InlineData(5, 5, 5, 5)]
    public void A_new_reading_takes_the_range_of_the_book_unless_narrowed(int? from, int? to, int expectedFrom, int expectedTo) =>
        ReadingRules.StartRange(Book, from, to).ShouldBe(new PageRange(expectedFrom, expectedTo));

    [Theory]
    [InlineData(null, 337)]
    [InlineData(337, null)]
    [InlineData(20, 10)]
    public void A_new_range_outside_the_book_is_refused(int? from, int? to) => ReadingRules.StartRange(Book, from, to).ShouldBeNull();

    [Theory]
    [InlineData(1, 300, 1, 320, 1, 320, true)] // unchanged after the book got shorter
    [InlineData(1, 300, 1, 320, 5, 310, true)]
    [InlineData(1, 300, 1, 320, 1, 321, false)]
    [InlineData(10, 400, 1, 300, 1, 400, true)] // overlapping: both together
    [InlineData(101, 200, 1, 100, 50, 150, true)] // adjoining
    [InlineData(200, 300, 1, 100, 200, 300, true)]
    [InlineData(200, 300, 1, 100, 50, 250, false)] // pages 101 to 199 belong to neither
    public void A_changed_range_lies_in_the_pages_of_the_book_or_of_the_reading(int bookFrom, int bookTo, int storedFrom, int storedTo, int from, int to,
        bool allowed) =>
        ReadingRules.MayUse(new PageRange(from, to), new PageRange(bookFrom, bookTo), new PageRange(storedFrom, storedTo)).ShouldBe(allowed);

    [Theory]
    [InlineData(ReadingStates.Open, ReadingStates.Finished)]
    [InlineData(ReadingStates.Open, ReadingStates.Abandoned)]
    [InlineData(ReadingStates.Abandoned, ReadingStates.Finished)]
    [InlineData(ReadingStates.Finished, ReadingStates.Abandoned)]
    public void Entering_a_closed_state_closes_today(string from, string to)
    {
        var current = new ReadingCurrent(Book, from, from == ReadingStates.Open ? null : Earlier);

        ReadingRules.Change(current, Book, new ReadingChange(Book, null, to), Today)
            .ShouldBe(new ReadingDecision(ReadingWriteStatus.Ok, Today));
    }

    [Fact]
    public void An_unchanged_closed_state_keeps_its_day_and_reopening_clears_it()
    {
        var finished = new ReadingCurrent(Book, ReadingStates.Finished, Earlier);

        ReadingRules.Change(finished, Book, new ReadingChange(Book, Today, ReadingStates.Finished), Today).ClosedOn.ShouldBe(Earlier);
        ReadingRules.Change(finished, Book, new ReadingChange(Book, null, ReadingStates.Open), Today).ShouldBe(new ReadingDecision(ReadingWriteStatus.Ok));
    }

    [Theory]
    [InlineData(ReadingStates.Open)]
    [InlineData(ReadingStates.Finished)]
    public void The_range_of_a_closed_reading_stays(string state)
    {
        var current = new ReadingCurrent(Book, ReadingStates.Finished, Earlier);

        ReadingRules.Change(current, Book, new ReadingChange(new PageRange(1, 100), null, state), Today).Status.ShouldBe(ReadingWriteStatus.Closed);
    }

    [Fact]
    public void An_open_reading_cannot_leave_the_book() =>
        ReadingRules.Change(new ReadingCurrent(Book, ReadingStates.Open, null), Book,
                new ReadingChange(new PageRange(1, 337), null, ReadingStates.Open), Today)
            .Status.ShouldBe(ReadingWriteStatus.OutsideBook);

    [Theory]
    [InlineData("open", "2027-01-01", 10, 20, ReadingWriteStatus.Ok)]
    [InlineData("open", null, 10, 20, ReadingWriteStatus.Ok)]
    [InlineData("open", "2027-01-02", 10, 20, ReadingWriteStatus.FutureDate)]
    [InlineData("open", "2027-01-01", 9, 20, ReadingWriteStatus.OutsideBook)]
    [InlineData("open", "2027-01-01", 10, 21, ReadingWriteStatus.OutsideBook)]
    [InlineData("finished", "2027-01-01", 10, 20, ReadingWriteStatus.Closed)]
    [InlineData("abandoned", null, 10, 20, ReadingWriteStatus.Closed)]
    public void Pages_are_recorded_only_in_an_open_reading_inside_its_range_and_not_ahead(string state, string? day, int from, int to,
        ReadingWriteStatus expected)
    {
        var readOn = day is null ? (DateOnly?)null : DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture);

        ReadingRules.Entry(new ReadingCurrent(new PageRange(10, 20), state, null), new ReadingEntryData(readOn, new PageRange(from, to)),
            new DateOnly(2027, 1, 1)).ShouldBe(expected);
    }
}
