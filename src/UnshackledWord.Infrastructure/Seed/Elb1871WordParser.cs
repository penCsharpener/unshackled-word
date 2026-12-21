using UnshackledWord.Domain.Models.Dbo;

namespace UnshackledWord.Infrastructure.Seed;

/// <summary>
/// Turns the lines of <c>assets/elberfelder1871-theword-export.txt</c> into <c>Elb1871Words</c> rows (ids from 1, in file order).
/// Shared by the importer (the Elberfelder 1871 importer in SeedDb) and by the seed tools that need the freshly parsed words without a
/// database (<c>anchor-check</c>, <c>export-seed</c>), so all of them see exactly the words a fresh install gets.
/// </summary>
public static class Elb1871WordParser
{
    public static List<Elb1871WordDbo> Parse(string[] lines)
    {
        var totalWords = new List<Elb1871WordDbo>();
        var id = 1;

        for (var i = 0; i < lines.Length; i++)
        {
            var lineItem = new ElbExportLineItem(lines[i]);
            AddWords(lineItem, positionOffset: 0);

            // Two export lines can carry one verse; the last line has no successor but is a verse like any other (Revelation 22:21).
            if (i + 1 < lines.Length)
            {
                var nextLineItem = new ElbExportLineItem(lines[i + 1]);
                if (lineItem.HebRefId.RefId == nextLineItem.HebRefId.RefId)
                {
                    AddWords(nextLineItem, positionOffset: lineItem.Words.Count);
                    i++;
                }
            }
        }

        return totalWords;

        void AddWords(ElbExportLineItem item, int positionOffset) =>
            totalWords.AddRange(item.Words.Select(x => new Elb1871WordDbo
            {
                Id = id++,
                BibleBookId = item.HebRefId.BookId,
                Chapter = item.HebRefId.Chapter,
                Verse = item.HebRefId.Verse,
                HebRefId = item.HebRefId.RefId,
                WordInContext = x.InContext,
                PlainWord = x.PlainWord,
                PositionInVerse = x.Order + positionOffset
            }));
    }
}
