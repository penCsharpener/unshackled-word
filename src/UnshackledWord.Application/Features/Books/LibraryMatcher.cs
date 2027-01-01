namespace UnshackledWord.Application.Features.Books;

/// <summary>
/// Which book of a file is the same as one that is here (roadmap 0047.16, <c>08-library-file.md</c>). Asked in the order of the file; books it called
/// new count as existing for the ones after them.
/// </summary>
public sealed class LibraryMatcher
{
    private readonly IReadOnlyDictionary<string, int> _isbns;
    private readonly IReadOnlyDictionary<string, int> _books;
    private readonly Dictionary<string, int> _fileIsbns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _fileBooks = new(StringComparer.Ordinal);

    /// <param name="isbns">ISBNs that are here, with their book.</param>
    /// <param name="books">Keys (<see cref="Key"/>) of the books that are here.</param>
    public LibraryMatcher(IReadOnlyDictionary<string, int> isbns, IReadOnlyDictionary<string, int> books)
    {
        _isbns = isbns;
        _books = books;
    }

    /// <summary>
    /// Title, set of authors and number of pages of a book without ISBN. The texts must already be lower case with single spaces; the database does
    /// that, for the stored and the imported ones alike.
    /// </summary>
    public static string Key(string title, IEnumerable<(string LastName, string FirstName)> authors, int pages) =>
        string.Join('\u0001', authors.Select(a => $"{a.LastName}\u0002{a.FirstName}").Distinct().Order(StringComparer.Ordinal).Prepend(title))
        + "\u0001" + pages.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public LibraryMatch Match(int position, IReadOnlyList<string> isbns, string key)
    {
        if (isbns.Count > 0)
        {
            foreach (var isbn in isbns)
            {
                if (_isbns.TryGetValue(isbn, out var bookId)) return new LibraryMatch(LibraryMatchKind.IsbnExists, bookId);
            }

            foreach (var isbn in isbns)
            {
                if (_fileIsbns.TryGetValue(isbn, out var earlier)) return new LibraryMatch(LibraryMatchKind.TwiceInFile, EarlierPosition: earlier);
            }
        }
        else
        {
            if (_books.TryGetValue(key, out var bookId)) return new LibraryMatch(LibraryMatchKind.SameBook, bookId);
            if (_fileBooks.TryGetValue(key, out var earlier)) return new LibraryMatch(LibraryMatchKind.TwiceInFile, EarlierPosition: earlier);
        }

        foreach (var isbn in isbns) _fileIsbns.Add(isbn, position);
        _fileBooks.TryAdd(key, position);

        return new LibraryMatch(LibraryMatchKind.New);
    }
}
