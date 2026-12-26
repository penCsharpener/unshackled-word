using System.Globalization;
using System.Text;

namespace UnshackledWord.Application.Features.Speakers;

/// <summary>The stable key of a speaker created in the app (roadmap 0041.6), in the form of the keys of <c>speakers.csv</c>.</summary>
public static class SpeakerKey
{
    // leaves room for the number that makes a key unique (Speakers."Key" is varchar(80))
    private const int MaxLength = 70;

    public static string From(string nameEn, string nameDe)
    {
        var key = Slug(nameEn);
        if (key.Length == 0)
        {
            key = Slug(nameDe);
        }

        return key.Length == 0 ? "speaker" : key;
    }

    /// <summary><paramref name="key"/>, or with the first free number appended.</summary>
    public static string Unique(string key, IReadOnlySet<string> taken)
    {
        var candidate = key;
        for (var i = 2; taken.Contains(candidate); i++)
        {
            candidate = FormattableString.Invariant($"{key}-{i}");
        }

        return candidate;
    }

    private static string Slug(string name)
    {
        var builder = new StringBuilder();
        foreach (var c in name.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString();
        return (slug.Length > MaxLength ? slug[..MaxLength] : slug).Trim('-');
    }
}
