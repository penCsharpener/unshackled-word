using UnshackledWord.Domain.Models.Publications;

namespace UnshackledWord.Application.Features.Books;

/// <summary>The ISBNs of a book as entered, in a form or in a file.</summary>
public static class LibraryIsbns
{
    /// <summary>13 digits, distinct and sorted; blank entries are ignored. False with the code of the first one that is no ISBN.</summary>
    public static bool TryRead(IEnumerable<string?>? inputs, out IReadOnlyList<string> isbns, out string code)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        isbns = [];
        code = string.Empty;

        foreach (var input in inputs ?? [])
        {
            if (string.IsNullOrWhiteSpace(input)) continue;

            var error = Isbn.TryNormalize(input, out var isbn13);
            if (error != IsbnError.None)
            {
                code = Code(error);
                return false;
            }

            found.Add(isbn13);
        }

        isbns = found.ToList();

        return true;
    }

    public static string Code(IsbnError error) =>
        error == IsbnError.CheckDigit ? LibraryErrorCodes.IsbnCheckDigit : LibraryErrorCodes.IsbnFormat;
}
