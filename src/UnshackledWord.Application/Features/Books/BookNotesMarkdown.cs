using System.Globalization;
using System.Text;

namespace UnshackledWord.Application.Features.Books;

/// <summary>
/// The notes on one book as a Markdown file (roadmap 0047.14, <c>07-book-notes.md</c>). Pure: no date in it, so two downloads of the same notes are
/// equal.
/// </summary>
public static class BookNotesMarkdown
{
    public const int MaxFileNameLength = 60;

    private const string Escaped = "\\`*_[]<>#|~&";

    /// <param name="language"><c>en</c>, everything else is German.</param>
    /// <param name="notes">In the order of <see cref="IBookNoteRepository.ListAsync"/>.</param>
    public static string Build(LibraryBook book, IReadOnlyList<StoredBookNote> notes, string? language)
    {
        var english = IsEnglish(language);
        var data = book.Data;
        var text = new StringBuilder();

        text.Append("# ").Append(Escape(data.Title)).Append('\n');
        if (data.Subtitle is { } subtitle) text.Append('\n').Append(EscapeLineStart(Escape(subtitle))).Append('\n');

        text.Append('\n');
        var authors = string.Join("; ", book.Authors.Select(a => Escape(a.FirstName is { } first ? $"{a.LastName}, {first}" : a.LastName)));
        if (authors.Length > 0) text.Append("- ").Append(english ? "Authors" : "Autoren").Append(": ").Append(authors).Append('\n');

        List<string> imprint = [];
        if (book.Publisher is { } publisher) imprint.Add(Escape(publisher.Name));
        if (data.Year is { } year) imprint.Add(year.ToString(CultureInfo.InvariantCulture));
        if (data.Edition is { } edition) imprint.Add(Edition(edition, english));
        if (imprint.Count > 0)
        {
            var label = book.Publisher is null ? (english ? "Published" : "Erschienen") : english ? "Publisher" : "Verlag";
            text.Append("- ").Append(label).Append(": ").AppendJoin(", ", imprint).Append('\n');
        }

        if (data.Isbns.Count > 0) text.Append("- ISBN: ").AppendJoin(", ", data.Isbns).Append('\n');

        foreach (var note in notes)
        {
            text.Append("\n## ").Append(Reference(note.Data.FromPage, note.Data.ToPage, note.Data.Line, language)).Append('\n');
            text.Append('\n').Append(Body(note.Data.BodyMarkdown)).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>"S. 34", "S. 34, Z. 12", "S. 34–36", "S. 34, Z. 12 bis S. 36" or "Zum ganzen Buch"; the page writes the same texts.</summary>
    public static string Reference(int? fromPage, int? toPage, int? line, string? language)
    {
        var english = IsEnglish(language);
        if (fromPage is not { } from) return english ? "The whole book" : "Zum ganzen Buch";

        var page = english ? "p." : "S.";
        if (line is { } l)
        {
            var start = $"{page} {from}, {(english ? "l." : "Z.")} {l}";

            return toPage is { } last ? $"{start} {(english ? "to" : "bis")} {page} {last}" : start;
        }

        return toPage is { } to ? $"{(english ? "pp." : "S.")} {from}–{to}" : $"{page} {from}";
    }

    /// <summary><c>notizen-title.md</c> in ASCII only, so it is safe on every system and in the <c>Content-Disposition</c> header.</summary>
    public static string FileName(string title, string? language)
    {
        var english = IsEnglish(language);
        var slug = new StringBuilder();

        foreach (var c in title.Normalize(NormalizationForm.FormC).ToLowerInvariant())
        {
            var part = c switch
            {
                'ä' => "ae",
                'ö' => "oe",
                'ü' => "ue",
                'ß' => "ss",
                _ => char.IsAsciiLetterOrDigit(c) ? c.ToString() : "-",
            };
            if (part == "-" && (slug.Length == 0 || slug[^1] == '-')) continue;

            slug.Append(part);
        }

        if (slug.Length > MaxFileNameLength) slug.Length = MaxFileNameLength;

        var name = slug.ToString().Trim('-');
        if (name.Length == 0) name = english ? "book" : "buch";

        return $"{(english ? "notes" : "notizen")}-{name}.md";
    }

    private static bool IsEnglish(string? language) => string.Equals(language, "en", StringComparison.OrdinalIgnoreCase);

    /// <summary>A number, as the form suggests ("3."), gets the word; other texts are written as entered.</summary>
    private static string Edition(string edition, bool english)
    {
        var number = edition.TrimEnd('.');
        if (number.Length == 0 || !number.All(char.IsAsciiDigit)) return Escape(edition);

        return english ? $"edition {number}" : $"{number}. Auflage";
    }

    /// <summary>Text of the book as plain text in one line.</summary>
    private static string Escape(string value)
    {
        var result = new StringBuilder(value.Length);
        foreach (var c in string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
        {
            if (Escaped.Contains(c)) result.Append('\\');
            result.Append(c);
        }

        return result.ToString();
    }

    /// <summary>A line of its own must not start a list, a quote or a rule.</summary>
    private static string EscapeLineStart(string line)
    {
        if (line.Length == 0) return line;
        if (line[0] is '-' or '+' or '=') return "\\" + line;

        var digits = line.TakeWhile(char.IsAsciiDigit).Count();

        return digits > 0 && digits < line.Length && line[digits] is '.' or ')' ? line.Insert(digits, "\\") : line;
    }

    /// <summary>
    /// The note as stored, with LF. A code block or comment the note leaves open is closed after it, so that it cannot swallow the notes that follow.
    /// </summary>
    private static string Body(string markdown)
    {
        var body = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n').TrimEnd();
        string? fence = null;
        var comment = false;

        foreach (var line in body.Split('\n'))
        {
            var start = line.TrimStart(' ');
            if (line.Length - start.Length > 3) start = string.Empty;

            if (fence is not null)
            {
                if (start.StartsWith(fence, StringComparison.Ordinal) && start.TrimEnd().All(c => c == fence[0])) fence = null;
            }
            else if (comment)
            {
                comment = !line.Contains("-->", StringComparison.Ordinal);
            }
            else if (Fence(start) is { } opened)
            {
                fence = opened;
            }
            else if (start.StartsWith("<!--", StringComparison.Ordinal))
            {
                comment = !line.Contains("-->", StringComparison.Ordinal);
            }
        }

        return fence is not null ? $"{body}\n{fence}" : comment ? $"{body}\n-->" : body;
    }

    /// <summary>The run of backticks or tildes that opens a code block, or null.</summary>
    private static string? Fence(string line)
    {
        if (line.Length < 3 || line[0] is not ('`' or '~')) return null;

        var length = line.TakeWhile(c => c == line[0]).Count();

        // backticks with a further backtick behind them are inline code
        return length < 3 || (line[0] == '`' && line.IndexOf('`', length) >= 0) ? null : line[..length];
    }
}
