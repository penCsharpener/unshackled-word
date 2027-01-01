namespace UnshackledWord.Domain.Models.Publications;

public enum IsbnError
{
    None,

    /// <summary>Not 10 or 13 digits (ISBN-10 may end in X), or an ISBN-13 without the prefix 978 or 979.</summary>
    Format,

    CheckDigit,
}

/// <summary>ISBN input of a printed edition (roadmap 0040.8) or a library book (roadmap 0047): ISBN-10 or ISBN-13, hyphens and spaces allowed, stored as 13 digits.</summary>
public static class Isbn
{
    public static IsbnError TryNormalize(string? input, out string isbn13)
    {
        isbn13 = string.Empty;
        if (input is null) return IsbnError.Format;

        // U+2010 to U+2013: the hyphens and dashes a copied ISBN may carry.
        var text = new string(input.Where(c => !char.IsWhiteSpace(c) && c != '-' && c is not (>= '\u2010' and <= '\u2013')).ToArray()).ToUpperInvariant();

        if (text.Length == 13)
        {
            if (!text.All(char.IsAsciiDigit) || !(text.StartsWith("978", StringComparison.Ordinal) || text.StartsWith("979", StringComparison.Ordinal)))
            {
                return IsbnError.Format;
            }

            if (CheckDigit13(text) != text[12]) return IsbnError.CheckDigit;

            isbn13 = text;
            return IsbnError.None;
        }

        if (text.Length != 10 || !text.Take(9).All(char.IsAsciiDigit) || !(char.IsAsciiDigit(text[9]) || text[9] == 'X')) return IsbnError.Format;

        var sum = 0;
        for (var i = 0; i < 10; i++)
        {
            sum += (10 - i) * (text[i] == 'X' ? 10 : text[i] - '0');
        }

        if (sum % 11 != 0) return IsbnError.CheckDigit;

        var body = string.Concat("978", text.AsSpan(0, 9));
        isbn13 = body + CheckDigit13(body);
        return IsbnError.None;
    }

    /// <summary>The 13th digit for the first twelve digits of <paramref name="digits"/>.</summary>
    private static char CheckDigit13(string digits)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
        }

        return (char)('0' + (10 - sum % 10) % 10);
    }
}
