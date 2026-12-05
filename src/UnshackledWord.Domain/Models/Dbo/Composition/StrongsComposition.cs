using System.Text.RegularExpressions;

namespace UnshackledWord.Domain.Models.Dbo.Composition;

/// <summary>The values the CHECK constraints of migration 0063 allow (roadmap 0034), and the composition state of an entry.</summary>
public static partial class StrongsComposition
{
    public const string Proposed = "proposed";
    public const string Confirmed = "confirmed";

    public const string KindPrefix = "prefix";
    public const string KindStem = "stem";
    public const string KindCompoundPart = "compoundPart";
    public const string KindDerivedFrom = "derivedFrom";
    public const string KindRoot = "root";
    public const string KindBorrowedFrom = "borrowedFrom";
    public const string KindVariantOf = "variantOf";

    public static readonly IReadOnlyList<string> Kinds = [KindPrefix, KindStem, KindCompoundPart, KindDerivedFrom, KindRoot, KindBorrowedFrom, KindVariantOf];

    public const string SourceTextParse = "text-parse";
    public const string SourceVocab = "vocab";
    public const string SourceAi = "ai";
    public const string SourceHuman = "human";

    public static readonly IReadOnlyList<string> Sources = [SourceTextParse, SourceVocab, SourceAi, SourceHuman];

    public const string Links = "links";
    public const string Primitive = "primitive";
    public const string Foreign = "foreign";
    public const string Unknown = "unknown";

    /// <summary>State of an entry without a confirmed check row (not an <see cref="Outcomes"/> value, never stored).</summary>
    public const string Unchecked = "unchecked";

    private static readonly string[] OutcomesByPrecedence = [Links, Primitive, Foreign, Unknown];

    /// <summary>The stored outcomes, in the precedence order of <see cref="State"/>.</summary>
    public static IReadOnlyList<string> Outcomes => OutcomesByPrecedence;

    /// <summary>Same pattern as the <c>…Key_CK</c> constraints: G/H, 4 or 5 digits, an optional letter (G1909, G20194, H1254A).</summary>
    [GeneratedRegex(@"^[GH][0-9]{4,5}[A-Za-z]?\z")]
    private static partial Regex KeyRegex();

    /// <summary>True for a key the tables accept; case-sensitive like the constraint (<c>g1909</c> and <c>G26</c> are rejected).</summary>
    public static bool IsValidKey(string? key) => key is not null && KeyRegex().IsMatch(key);

    /// <summary>
    /// The state of an entry from the confirmed outcomes of its match keys (a number without letter has several variant keys). Proposed rows do
    /// not count. Precedence <c>links</c> &gt; <c>primitive</c> &gt; <c>foreign</c> &gt; <c>unknown</c>; no confirmed outcome = <see cref="Unchecked"/>.
    /// </summary>
    public static string State(IEnumerable<string> confirmedOutcomes)
    {
        // Outcomes is in precedence order: the lowest index found wins
        var best = Outcomes.Count;
        foreach (var outcome in confirmedOutcomes)
        {
            var index = Array.IndexOf(OutcomesByPrecedence, outcome);
            if (index >= 0 && index < best)
            {
                best = index;
            }
        }

        return best == Outcomes.Count ? Unchecked : Outcomes[best];
    }
}
