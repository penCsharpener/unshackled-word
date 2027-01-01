using System.Text;
using NSubstitute;
using Shouldly;
using UnshackledWord.Application.Features.Books;
using Xunit;

namespace UnshackledWord.Application.Tests.Features.Books;

public class BookNotesMarkdownTests
{
    private static LibraryBook Book(string title = "Grundriss der Glaubenslehre", string? subtitle = "Ein Beispielbuch",
        string? publisher = "Beispielverlag", int? year = 2019, string? edition = "2.", string[]? isbns = null) => new(1,
        new BookData(title, subtitle, [1], publisher is null ? null : 1, 1, 300, year, edition, null, isbns ?? ["9780000000002"]),
        [new LibraryAuthorName(1, "Muster", "Johann", null)],
        publisher is null ? null : new LibraryPublisherName(1, publisher, null),
        5);

    private static StoredBookNote Note(string body, int? from = null, int? to = null, int? line = null) =>
        new(Guid.NewGuid(), 1, new BookNoteData(from, to, line, body), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    [Fact]
    public void The_example_of_the_roadmap_comes_out_exactly()
    {
        var text = BookNotesMarkdown.Build(Book(),
            [Note("Guter Überblick, Register am Ende."), Note("Vergleiche Röm 8,28.", 34, line: 12)], "de");

        text.ShouldBe("""
            # Grundriss der Glaubenslehre

            Ein Beispielbuch

            - Autoren: Muster, Johann
            - Verlag: Beispielverlag, 2019, 2. Auflage
            - ISBN: 9780000000002

            ## Zum ganzen Buch

            Guter Überblick, Register am Ende.

            ## S. 34, Z. 12

            Vergleiche Röm 8,28.

            """.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData(null, null, null, "Zum ganzen Buch", "The whole book")]
    [InlineData(34, null, null, "S. 34", "p. 34")]
    [InlineData(34, null, 12, "S. 34, Z. 12", "p. 34, l. 12")]
    [InlineData(34, 36, null, "S. 34–36", "pp. 34–36")]
    [InlineData(34, 36, 12, "S. 34, Z. 12 bis S. 36", "p. 34, l. 12 to p. 36")]
    public void The_reference_in_both_languages(int? from, int? to, int? line, string german, string english)
    {
        BookNotesMarkdown.Reference(from, to, line, "de").ShouldBe(german);
        BookNotesMarkdown.Reference(from, to, line, "en").ShouldBe(english);
    }

    [Fact]
    public void Markdown_in_the_book_data_stays_readable_text()
    {
        var text = BookNotesMarkdown.Build(Book("C# and *stars*\nsecond", "1. part", "A_B [x] <i>", edition: "rev. *2*"), [], "de");

        text.ShouldStartWith("# C\\# and \\*stars\\* second\n\n1\\. part\n");
        text.ShouldContain("- Verlag: A\\_B \\[x\\] \\<i\\>, 2019, rev. \\*2\\*\n");
    }

    [Fact]
    public void Missing_fields_are_left_out()
    {
        var text = BookNotesMarkdown.Build(Book(subtitle: null, publisher: null, year: null, edition: null, isbns: []), [], "en");

        text.ShouldBe("# Grundriss der Glaubenslehre\n\n- Authors: Muster, Johann\n");
        BookNotesMarkdown.Build(Book(publisher: null), [], "de").ShouldContain("- Erschienen: 2019, 2. Auflage\n");
    }

    [Fact]
    public void The_body_is_written_as_stored_with_lf()
    {
        var body = "### Heading\r\n\r\n    code *x*\r\nRöm 8,28";

        BookNotesMarkdown.Build(Book(), [Note(body)], "de").ShouldEndWith("\n\n### Heading\n\n    code *x*\nRöm 8,28\n");
    }

    [Theory]
    [InlineData("```\nopen", "\n```\n")]
    [InlineData("~~~~ js\n~~~\nopen", "\n~~~~\n")]
    [InlineData("<!-- open", "\n-->\n")]
    [InlineData("```\nclosed\n```", "\nclosed\n```\n")]
    [InlineData("```inline``` text", "```inline``` text\n")]
    public void An_open_block_does_not_swallow_the_next_note(string body, string end)
    {
        var text = BookNotesMarkdown.Build(Book(), [Note(body), Note("next", 5)], "de");

        text.ShouldContain(end + "\n## S. 5\n");
    }

    [Theory]
    [InlineData("Grundriss der Glaubenslehre", "de", "notizen-grundriss-der-glaubenslehre.md")]
    [InlineData("Über Maße: Öl & Ärger?", "de", "notizen-ueber-masse-oel-aerger.md")]
    [InlineData("../..\\CON \"x\"\r\n", "en", "notes-con-x.md")]
    [InlineData("Καινὴ Διαθήκη", "de", "notizen-buch.md")]
    [InlineData("תורה", "en", "notes-book.md")]
    public void The_file_name_is_safe(string title, string language, string expected) =>
        BookNotesMarkdown.FileName(title, language).ShouldBe(expected);

    [Fact]
    public void A_long_title_is_cut()
    {
        var name = BookNotesMarkdown.FileName(new string('a', 59) + " bcd", "de");

        name.ShouldBe("notizen-" + new string('a', 59) + ".md");
    }

    [Fact]
    public async Task Without_own_notes_there_is_no_file()
    {
        var library = Substitute.For<ILibraryRepository>();
        var notes = Substitute.For<IBookNoteRepository>();
        notes.ListAsync(default, default, default).ReturnsForAnyArgs([]);
        var service = new BookNoteDownloadService(library, notes);

        (await service.BuildAsync(5, 1, "de", TestContext.Current.CancellationToken)).Status.ShouldBe(LibraryStatus.NotFound);
        (await service.BuildAsync(5, null, "de", TestContext.Current.CancellationToken)).Status.ShouldBe(LibraryStatus.Invalid);
    }

    [Fact]
    public async Task The_file_is_utf8_without_a_bom()
    {
        var library = Substitute.For<ILibraryRepository>();
        var notes = Substitute.For<IBookNoteRepository>();
        library.GetBookAsync(default, default).ReturnsForAnyArgs(Book());
        notes.ListAsync(5, 1, default).ReturnsForAnyArgs([Note("ü")]);

        var outcome = await new BookNoteDownloadService(library, notes).BuildAsync(5, 1, null, TestContext.Current.CancellationToken);

        outcome.Response!.Content[0].ShouldBe((byte)'#');
        Encoding.UTF8.GetString(outcome.Response.Content).ShouldEndWith("ü\n");
        outcome.Response.FileName.ShouldBe("notizen-grundriss-der-glaubenslehre.md");
    }
}
