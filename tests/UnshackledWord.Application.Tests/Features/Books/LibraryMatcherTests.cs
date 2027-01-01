using Shouldly;
using UnshackledWord.Application.Features.Books;
using Xunit;

namespace UnshackledWord.Application.Tests.Features.Books;

public class LibraryMatcherTests
{
    private static readonly string Here = LibraryMatcher.Key("holiness", [("ryle", "john")], 300);

    private static LibraryMatcher Matcher() => new(new Dictionary<string, int> { ["9780000000002"] = 7 }, new Dictionary<string, int> { [Here] = 8 });

    [Fact]
    public void Any_known_isbn_drops_the_book_and_the_new_one_is_not_remembered()
    {
        var matcher = Matcher();

        matcher.Match(1, ["9783161484100", "9780000000002"], "a").ShouldBe(new LibraryMatch(LibraryMatchKind.IsbnExists, 7));
        matcher.Match(2, ["9783161484100"], "b").Kind.ShouldBe(LibraryMatchKind.New);
    }

    [Fact]
    public void A_book_with_a_new_isbn_is_added_although_the_title_exists() =>
        Matcher().Match(1, ["9783161484100"], Here).Kind.ShouldBe(LibraryMatchKind.New);

    [Fact]
    public void Without_isbn_title_authors_and_pages_decide()
    {
        var matcher = Matcher();

        matcher.Match(1, [], Here).ShouldBe(new LibraryMatch(LibraryMatchKind.SameBook, 8));
        matcher.Match(2, [], LibraryMatcher.Key("holiness", [("ryle", "john")], 301)).Kind.ShouldBe(LibraryMatchKind.New);
        LibraryMatcher.Key("t", [("b", ""), ("a", "x")], 1).ShouldBe(LibraryMatcher.Key("t", [("a", "x"), ("b", "")], 1));
    }

    [Fact]
    public void Books_added_from_the_file_count_as_existing()
    {
        var matcher = Matcher();
        matcher.Match(1, ["9783161484100"], "a");

        matcher.Match(2, ["9783161484100"], "b").ShouldBe(new LibraryMatch(LibraryMatchKind.TwiceInFile, EarlierPosition: 1));
        matcher.Match(3, [], "a").ShouldBe(new LibraryMatch(LibraryMatchKind.TwiceInFile, EarlierPosition: 1));
    }
}
