namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>Consecutive verses of one chapter, in Elberfelder counting. One passage is one task.</summary>
public sealed record SpeakerRunPassage(int BibleBookId, int Chapter, int FromVerse, int ToVerse)
{
    public int FromHebRefId => BibleBookId * 1_000_000 + Chapter * 1000 + FromVerse;

    public int ToHebRefId => BibleBookId * 1_000_000 + Chapter * 1000 + ToVerse;
}

/// <summary>Groups the verses with asked words into passages (roadmap 0041.8a), pure.</summary>
public static class SpeakerRunPassages
{
    /// <summary>A longer run of verses is cut at the verse border.</summary>
    public const int MaxVerses = 12;

    /// <summary>
    /// <paramref name="hebRefIds"/> in Bible order, a verse may repeat. Consecutive verses of one chapter are one passage of at most
    /// <see cref="MaxVerses"/> verses; <paramref name="limit"/> takes the first passages.
    /// </summary>
    public static List<SpeakerRunPassage> Group(IEnumerable<int> hebRefIds, int? limit = null)
    {
        var passages = new List<SpeakerRunPassage>();
        SpeakerRunPassage? open = null;

        foreach (var id in hebRefIds)
        {
            var book = id / 1_000_000;
            var chapter = id / 1000 % 1000;
            var verse = id % 1000;

            if (open is not null && open.BibleBookId == book && open.Chapter == chapter && verse <= open.ToVerse + 1 && verse - open.FromVerse < MaxVerses)
            {
                open = open with { ToVerse = Math.Max(open.ToVerse, verse) };
                passages[^1] = open;

                continue;
            }

            if (passages.Count == limit)
            {
                break;
            }

            open = new SpeakerRunPassage(book, chapter, verse, verse);
            passages.Add(open);
        }

        return passages;
    }
}
