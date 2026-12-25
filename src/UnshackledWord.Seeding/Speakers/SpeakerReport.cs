using System.Globalization;
using System.Text;
using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Seeding.Speakers;

/// <summary>
/// The text of <c>temp/speakers/report.tsv</c>: one line per book and one per testament. SourceWords and Aligned count the words of the downloaded list
/// (Hebrew: words, not morphemes); WithSpeaker (spans), FilledFromGlyssen and Open count STEP words. Errors follow as lines starting with "#".
/// </summary>
public static class SpeakerReport
{
    public static string Format(IReadOnlyList<SpeakerBookReport> books, IEnumerable<string> errors)
    {
        var text = new StringBuilder("Book\tSourceWords\tAligned\tAlignedPercent\tWithSpeaker\tFilledFromGlyssen\tOpen\n");
        foreach (var book in books)
        {
            Append(text, MaculaBookCodes.GetCode(book.BibleBookId), book);
        }

        Append(text, "OT", Total(books.Where(b => b.BibleBookId < 40)));
        Append(text, "NT", Total(books.Where(b => b.BibleBookId >= 40)));
        foreach (var error in errors)
        {
            text.Append("# ").Append(error).Append('\n');
        }

        return text.ToString();
    }

    public static SpeakerBookReport Total(IEnumerable<SpeakerBookReport> books)
    {
        var list = books.ToList();
        return new SpeakerBookReport(0, list.Sum(b => b.SourceWords), list.Sum(b => b.Aligned), list.Sum(b => b.WithSpeaker), list.Sum(b => b.Filled), list.Sum(b => b.Open));
    }

    private static void Append(StringBuilder text, string label, SpeakerBookReport b) =>
        text.Append(CultureInfo.InvariantCulture, $"{label}\t{b.SourceWords}\t{b.Aligned}\t{b.Rate:0.00}\t{b.WithSpeaker}\t{b.Filled}\t{b.Open}\n");
}
