using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Features.StrongsGerman;

/// <summary>One English text to translate: <see cref="Raw"/> is the stored value (its hash is the <c>SourceHash</c>), <see cref="English"/> what the model gets.</summary>
public sealed record StrongsGermanSource(string Key, string Kind, string Raw, string English)
{
    public string? SourceHash => StrongsGermanText.HashSource(Raw);
}

/// <summary>A requested text that cannot be translated (no English, or longer than <see cref="StrongsGermanSources.MaxEnglishLength"/>).</summary>
public sealed record StrongsGermanSkip(string Key, string Kind, string Reason);

/// <summary>
/// The English texts of roadmap 0036.2 that the AI translates (pure). Decision: the model gets the full cleaned text (STEP lexicon: markup stripped, line breaks kept),
/// up to <see cref="MaxEnglishLength"/> characters (the longest STEP text is about 7000); a longer text is skipped instead of cut, because a partial translation
/// would look complete. <c>kjvDef</c> is never translated: it only lists English renderings.
/// </summary>
public static class StrongsGermanSources
{
    public const int MaxEnglishLength = 12_000;

    public static readonly IReadOnlyList<string> TranslatableKinds =
        [StrongsGermanText.KindLexicon, StrongsGermanText.KindDerivation, StrongsGermanText.KindStrongsDef];

    public static bool IsTranslatable(string? kind) => kind is not null && TranslatableKinds.Contains(kind);

    /// <param name="lexiconKey">Key of the lexicon entry (H1254A), or null when the request has none.</param>
    /// <param name="lexiconRaw"><c>StepStrongsLexicon.Lexicon</c>; null leaves the part out silently.</param>
    /// <param name="dictionary">Dictionary row (base key); null leaves its parts out.</param>
    /// <param name="kinds">Requested kinds; null = all translatable. An explicitly requested kind without text is reported as skipped.</param>
    public static (List<StrongsGermanSource> Sources, List<StrongsGermanSkip> Skipped) Build(string? lexiconKey, string? lexiconRaw, StrongsDictionaryEntry? dictionary,
        IReadOnlyCollection<string>? kinds)
    {
        var sources = new List<StrongsGermanSource>();
        var skipped = new List<StrongsGermanSkip>();

        bool Wanted(string kind) => kinds is null || kinds.Contains(kind);

        void Add(string key, string kind, string? raw, string english, bool tooLong)
        {
            if (english.Length == 0)
            {
                if (kinds is not null)
                {
                    skipped.Add(new StrongsGermanSkip(key, kind, "No English text."));
                }

                return;
            }

            if (tooLong || english.Length > MaxEnglishLength)
            {
                skipped.Add(new StrongsGermanSkip(key, kind, $"English text longer than {MaxEnglishLength} characters."));

                return;
            }

            sources.Add(new StrongsGermanSource(key, kind, raw!, english));
        }

        if (lexiconKey is not null && Wanted(StrongsGermanText.KindLexicon) && (lexiconRaw is not null || kinds is not null))
        {
            var (text, truncated) = LexiconTextCleaner.CleanLines(lexiconRaw, MaxEnglishLength);
            Add(lexiconKey, StrongsGermanText.KindLexicon, lexiconRaw, text, truncated);
        }

        if (dictionary is not null)
        {
            if (Wanted(StrongsGermanText.KindDerivation))
            {
                Add(dictionary.Key, StrongsGermanText.KindDerivation, dictionary.Derivation, Normalize(dictionary.Derivation), false);
            }

            if (Wanted(StrongsGermanText.KindStrongsDef))
            {
                Add(dictionary.Key, StrongsGermanText.KindStrongsDef, dictionary.StrongsDef, Normalize(dictionary.StrongsDef), false);
            }
        }

        return (sources, skipped);
    }

    private static string Normalize(string? value) => value?.Replace("\r\n", "\n").Trim() ?? string.Empty;
}

/// <summary>An entry of the bulk selection: the lexicon row, its dictionary base row and which German rows (any status) exist already.</summary>
public sealed record StrongsGermanCandidate(string Key, string? Lexicon, string DictionaryKey, string? Derivation, string? StrongsDef, bool HasLexicon, bool HasDerivation,
    bool HasStrongsDef, long Occurrences);

/// <summary>The texts one bulk call translates for an entry (<see cref="Key"/> = lexicon key).</summary>
public sealed record StrongsGermanEntryPlan(string Key, IReadOnlyList<StrongsGermanSource> Sources, IReadOnlyList<StrongsGermanSkip> Skipped);

public static class StrongsGermanBatch
{
    /// <summary>
    /// The plan of a run from the candidates in run order: only parts without any German row; the dictionary parts of a base key go to the first entry that has them
    /// (variants H1254A/H1254B share one dictionary row). Entries without anything to ask are left out.
    /// </summary>
    public static List<StrongsGermanEntryPlan> Plan(IEnumerable<StrongsGermanCandidate> ordered)
    {
        var plans = new List<StrongsGermanEntryPlan>();
        var dictionarySeen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var c in ordered)
        {
            var dictionary = dictionarySeen.Contains(c.DictionaryKey)
                ? null
                : new StrongsGermanEntryDictionary(c.DictionaryKey, c.HasDerivation ? null : c.Derivation, c.HasStrongsDef ? null : c.StrongsDef).ToEntry();
            var (sources, skipped) = StrongsGermanSources.Build(c.Key, c.HasLexicon ? null : c.Lexicon, dictionary, null);

            if (sources.Any(s => s.Kind != StrongsGermanText.KindLexicon))
            {
                dictionarySeen.Add(c.DictionaryKey);
            }

            if (sources.Count > 0 || skipped.Count > 0)
            {
                plans.Add(new StrongsGermanEntryPlan(c.Key, sources, skipped));
            }
        }

        return plans;
    }

    /// <summary>Candidates fetched per query: twice the run, at least 500, so entries without work rarely need a second page.</summary>
    public static int PageSize(int limit) => Math.Max(500, limit * 2);

    /// <summary>
    /// The plans of a run from candidates fetched page by page (<paramref name="fetch"/>(offset, count) in run order): <see cref="Plan"/> over all pages so far, until
    /// <paramref name="limit"/> plans have texts to ask or the candidates are exhausted; trimmed by <see cref="Take"/>. A candidate whose plan is empty still uses a
    /// row of the page but no slot of the run, so it cannot keep the run from reaching the entries behind it.
    /// </summary>
    public static async Task<List<StrongsGermanEntryPlan>> PlanPagedAsync(Func<int, int, CancellationToken, Task<IReadOnlyList<StrongsGermanCandidate>>> fetch, int limit,
        int pageSize, CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        var candidates = new List<StrongsGermanCandidate>();

        while (true)
        {
            var page = await fetch(candidates.Count, pageSize, token);
            candidates.AddRange(page);
            var plans = Plan(candidates);

            if (page.Count < pageSize || plans.Count(p => p.Sources.Count > 0) >= limit)
            {
                return Take(plans, limit);
            }
        }
    }

    /// <summary>
    /// The plans up to and including the <paramref name="limit"/>-th one with texts to ask; plans with only skipped texts (too long) before it stay, so the run records
    /// them and later runs do not select them again.
    /// </summary>
    public static List<StrongsGermanEntryPlan> Take(IReadOnlyList<StrongsGermanEntryPlan> plans, int limit)
    {
        var taken = new List<StrongsGermanEntryPlan>();
        var withWork = 0;

        foreach (var plan in plans)
        {
            if (withWork >= limit)
            {
                break;
            }

            taken.Add(plan);

            if (plan.Sources.Count > 0)
            {
                withWork++;
            }
        }

        return taken;
    }

    private sealed record StrongsGermanEntryDictionary(string Key, string? Derivation, string? StrongsDef)
    {
        public StrongsDictionaryEntry ToEntry() => new(Key, string.Empty, null, Derivation, StrongsDef, null);
    }
}
