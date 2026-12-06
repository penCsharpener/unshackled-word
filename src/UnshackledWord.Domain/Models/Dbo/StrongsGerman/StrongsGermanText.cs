using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace UnshackledWord.Domain.Models.Dbo.StrongsGerman;

/// <summary>The values the CHECK constraints of migration 0064 allow (roadmap 0036) and the key rules of <c>StrongsGermanTexts</c>.</summary>
public static partial class StrongsGermanText
{
    public const string Proposed = "proposed";
    public const string Approved = "approved";

    public static readonly IReadOnlyList<string> Statuses = [Approved, Proposed];

    /// <summary>The English STEP lexicon text (<c>StepStrongsLexicon.Lexicon</c>), keyed by <c>StrongsKey</c>.</summary>
    public const string KindLexicon = "lexicon";

    /// <summary>Open Scriptures dictionary: the derivation ("from G1909 and G2476"), keyed by the base number.</summary>
    public const string KindDerivation = "derivation";

    /// <summary>Open Scriptures dictionary: Strong's own definition.</summary>
    public const string KindStrongsDef = "strongsDef";

    /// <summary>Open Scriptures dictionary: the KJV renderings.</summary>
    public const string KindKjvDef = "kjvDef";

    public static readonly IReadOnlyList<string> DictionaryKinds = [KindDerivation, KindStrongsDef, KindKjvDef];
    public static readonly IReadOnlyList<string> Kinds = [KindLexicon, KindDerivation, KindStrongsDef, KindKjvDef];

    public const string SourceAi = "ai";
    public const string SourceHuman = "human";

    public static readonly IReadOnlyList<string> Sources = [SourceAi, SourceHuman];

    /// <summary>Longest text the table accepts (<c>StrongsGermanTexts_Text_CK</c>).</summary>
    public const int MaxTextLength = 20_000;

    [GeneratedRegex(@"^[GH][0-9]{4,5}[A-Za-z]?\z")]
    private static partial Regex LexiconKeyRegex();

    [GeneratedRegex(@"^[GH][0-9]{4,5}\z")]
    private static partial Regex DictionaryKeyRegex();

    [GeneratedRegex(@"^[0-9a-f]{64}\z")]
    private static partial Regex HashRegex();

    public static bool IsKind(string? kind) => kind is not null && Kinds.Contains(kind);

    public static bool IsStatus(string? status) => status is Approved or Proposed;

    public static bool IsSource(string? source) => source is SourceAi or SourceHuman;

    /// <summary>True for a key the table accepts for <paramref name="kind"/>: the lexicon allows a letter (H1254A), the dictionary kinds take the base number only (H1254).</summary>
    public static bool IsValidKey(string? kind, string? key) =>
        key is not null && (kind == KindLexicon ? LexiconKeyRegex().IsMatch(key) : IsKind(kind) && DictionaryKeyRegex().IsMatch(key));

    public static bool IsValidHash(string? hash) => hash is null || HashRegex().IsMatch(hash);

    /// <summary>SHA-256 (lower-case hex) of the raw English source value; null for an empty value.</summary>
    public static string? HashSource(string? english) =>
        string.IsNullOrEmpty(english) ? null : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(english)));

    /// <summary>The <c>StepStrongsLexicon.StrongsKey</c> of an entry, computed like the generated column (Aramaic uses H, Extra kept as stored).</summary>
    public static string LexiconKey(int languageId, int number, string? extra) =>
        $"{(languageId == 2 ? 'G' : 'H')}{number:D4}{extra}";

    /// <summary>The <c>StrongsDictionary.Key</c> of a number: G/H and the number padded to 4 digits, no letter.</summary>
    public static string DictionaryKey(bool hebrew, int number) => $"{(hebrew ? 'H' : 'G')}{number:D4}";
}
