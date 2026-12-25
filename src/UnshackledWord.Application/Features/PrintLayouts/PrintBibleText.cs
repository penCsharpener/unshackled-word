namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>One word of Elb1871, as stored.</summary>
public readonly record struct PrintTextWord(int HebRefId, int PositionInVerse, string WordInContext);

/// <summary>A recorded column start (table <c>PrintLayoutColumns</c>).</summary>
public sealed record RecordedColumn(int Page, int Column, int HebRefId, int Position, string QuotedWord);

/// <summary>
/// The whole Elb1871 text as one sequence of words with their running character counts, the input of <see cref="PrintColumnEstimator"/>.
/// A word counts its characters plus one for the space after it. Immutable.
/// </summary>
public sealed class PrintBibleText
{
    private readonly int[] _hebRefIds;
    private readonly int[] _positions;
    private readonly string[] _words;
    private readonly int[] _characters;
    private readonly int[] _bookStarts;

    private PrintBibleText(int[] hebRefIds, int[] positions, string[] words)
    {
        _hebRefIds = hebRefIds;
        _positions = positions;
        _words = words;
        _characters = new int[words.Length + 1];
        var bookStarts = new List<int>();
        for (var i = 0; i < words.Length; i++)
        {
            _characters[i + 1] = _characters[i] + words[i].Length + 1;
            if (i == 0 || Book(hebRefIds[i]) != Book(hebRefIds[i - 1]))
            {
                bookStarts.Add(i);
            }
        }

        _bookStarts = bookStarts.ToArray();

        static int Book(int hebRefId) => hebRefId / 1_000_000;
    }

    /// <summary><paramref name="words"/> in reading order: by <c>HebRefId</c>, then <c>PositionInVerse</c>.</summary>
    public static PrintBibleText Create(IEnumerable<PrintTextWord> words)
    {
        var hebRefIds = new List<int>();
        var positions = new List<int>();
        var texts = new List<string>();
        // Most words occur many times; one string each keeps the cached Bible small.
        var pool = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var word in words)
        {
            hebRefIds.Add(word.HebRefId);
            positions.Add(word.PositionInVerse);
            if (!pool.TryGetValue(word.WordInContext, out var text))
            {
                pool.Add(word.WordInContext, text = word.WordInContext);
            }

            texts.Add(text);
        }

        return new PrintBibleText(hebRefIds.ToArray(), positions.ToArray(), texts.ToArray());
    }

    public int Count => _words.Length;

    public int HebRefId(int index) => _hebRefIds[index];

    public int Position(int index) => _positions[index];

    public string Word(int index) => _words[index];

    /// <summary>Characters before the word at <paramref name="index"/>; <see cref="Count"/> gives the total.</summary>
    public int CharactersBefore(int index) => _characters[index];

    /// <summary>Indexes of the first word of every Bible book.</summary>
    public IReadOnlyList<int> BookStarts => _bookStarts;

    /// <summary>The word whose start is nearest to <paramref name="characters"/>.</summary>
    public int NearestWord(long characters)
    {
        var at = Array.BinarySearch(_characters, 0, Count, (int)characters);
        if (at >= 0) return at;

        var after = ~at;
        if (after >= Count) return Count - 1;

        return after > 0 && characters - _characters[after - 1] <= _characters[after] - characters ? after - 1 : after;
    }

    /// <summary>
    /// The word at that place. If it is gone, <c>Exact</c> is false and the index is the nearest following word of the verse (else its last
    /// word), or the first word after the missing verse. -1 only for an empty text.
    /// </summary>
    public (int Index, bool Exact) Find(int hebRefId, int position)
    {
        var at = Array.BinarySearch(_hebRefIds, hebRefId);
        if (at < 0)
        {
            return (Math.Min(~at, Count - 1), false);
        }

        while (at > 0 && _hebRefIds[at - 1] == hebRefId) at--;

        while (_positions[at] < position && at + 1 < Count && _hebRefIds[at + 1] == hebRefId) at++;

        return (at, _positions[at] == position);
    }

    public bool SameAs(PrintBibleText other) =>
        _hebRefIds.AsSpan().SequenceEqual(other._hebRefIds) && _positions.AsSpan().SequenceEqual(other._positions)
        && _words.AsSpan().SequenceEqual(other._words);
}
