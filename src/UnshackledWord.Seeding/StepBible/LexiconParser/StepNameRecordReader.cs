namespace UnshackledWord.Seeding.StepBible.LexiconParser;

/// <summary>Splits the lines of the STEP names file (TIPNR) into its person, place and other records.</summary>
public static class StepNameRecordReader
{
    // every record starts with "$========== KIND" and ends at the next line starting with '$'; the column descriptions
    // at the head of each section have no space after the '=' and "EXCLUDED OTHER" records are left out on purpose
    private const string RecordStart = "$========== ";

    private static readonly StepLexiconStrategyFactory Factory = new();

    public static IEnumerable<ILexiconEntry<BibleEntity>> Read(IEnumerable<string> lines)
    {
        var entryLines = new List<(LineType LineType, string Line)>();
        var recordType = LineType.None;

        foreach (var line in lines)
        {
            if (line.StartsWith('$'))
            {
                if (recordType is not LineType.None && entryLines.Count > 0)
                {
                    yield return Factory.GetLexiconStrategy(recordType).Parse(entryLines);
                }

                recordType = GetRecordType(line);
                entryLines = [];
                continue;
            }

            if (recordType is LineType.None)
            {
                continue;
            }

            var lineType = entryLines.Count == 0 ? LineType.First : GetLineType(line);
            if (lineType is not LineType.None)
            {
                entryLines.Add((lineType, line));
            }
        }

        if (recordType is not LineType.None && entryLines.Count > 0)
        {
            yield return Factory.GetLexiconStrategy(recordType).Parse(entryLines);
        }
    }

    private static LineType GetRecordType(string line)
    {
        if (!line.StartsWith(RecordStart))
        {
            return LineType.None;
        }

        return line[RecordStart.Length..] switch
        {
            var s when s.StartsWith("PERSON") => LineType.AnnouncePerson,
            var s when s.StartsWith("PLACE") => LineType.AnnouncePlace,
            var s when s.StartsWith("OTHER") => LineType.AnnounceOther,
            _ => LineType.None,
        };
    }

    // "– Named", "– Greek", "– Spelled" … all carry a form of the name; "– Total" only sums them up
    private static LineType GetLineType(string line) => line switch
    {
        _ when line.StartsWith("– Total") => LineType.None,
        _ when line.StartsWith('–') => LineType.Named,
        _ when line.StartsWith("@Briefest=") => LineType.Briefest,
        _ when line.StartsWith("@Brief=") => LineType.Brief,
        _ when line.StartsWith("@Short=") => LineType.Short,
        _ when line.StartsWith("@Article=") => LineType.Article,
        _ => LineType.None,
    };
}
