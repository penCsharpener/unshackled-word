using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Vocab;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.Models.Vocab;

namespace UnshackledWord.Application.Features.Composition.Sync;

/// <summary>A confirmed composition set as the write-back reads it (roadmap 0034.11).</summary>
public sealed record CompositionWriteBackSet(string Key, string Source, string Outcome, IReadOnlyList<CompositionPlanPart> Parts);

/// <summary>
/// The root of a word in the shape of the vocab tables: the stripped prepositions (keys, word order) and the root (key, and for Hebrew the root consonants).
/// <see cref="IsSimple"/>: the word is its own root (a <c>primitive</c> set).
/// </summary>
public sealed record CompositionRootShape(IReadOnlyList<string> PrefixKeys, string? RootKey, string? RootLetters, bool IsSimple);

/// <summary>The root a vocab entry has now (<c>VocabEntryRoots</c>): origin, prefix keys, root key and root text.</summary>
public sealed record CompositionExistingRoot(string Origin, IReadOnlyList<string> PrefixKeys, string? RootKey, string RootText);

/// <summary>Why a composition set is not written to the vocab roots. The text is shown in the job result (English, like the other seed reports).</summary>
public static class CompositionVocabSkip
{
    public const string FromVocab = "the set came from the vocab roots";
    public const string NoVocabShape = "the set has no vocab shape (compound part, borrowed word, variant or other)";
    public const string NotAPreposition = "a prefix is not one of the prepositions of the vocab roots";
    public const string Hedged = "the set is hedged (wahrscheinlich)";
    public const string OutcomeNoRoot = "the outcome (foreign or unknown) has no root";
    public const string RootNotInLexicon = "root key not in lexicon";
    public const string RootLanguage = "root key of another language";
    public const string SelfReference = "root or prefix is the word itself";
    public const string NotAVerb = "the root or the primitive word is not a Hebrew or Aramaic verb";
    public const string RootLetters = "root letters are not 2 to 4 Hebrew consonants";
    public const string NotMainKey = "not the main key of its vocab entry (only the main key has a root row)";
    public const string UnknownSource = "unknown source";
    public const string Validator = "vocab root rules: ";
    public const string LemmaMismatch = "the verb is not its own root by the lemma consonants";
}

/// <summary>The result of <see cref="CompositionVocabTranslator.Translate"/>: the vocab shape or the reason for none.</summary>
public sealed record CompositionVocabTranslation(CompositionRootShape? Shape, string? SkipReason);

/// <summary>
/// Pure translation of a confirmed composition set into the vocab root shape (docs/roadmaps/0034-word-composition/07-vocab.md, section 4). Greek: prefix parts
/// whose key is a preposition of the vocab table plus the <c>stem</c>, or one <c>derivedFrom</c> without prefixes; a <c>primitive</c> word is its own root.
/// Hebrew/Aramaic: the <c>root</c> part (a verb key or root letters); a <c>primitive</c> verb is its own root. Hedged sets, compound parts, a prefix that is not a preposition
/// (ἀ-), borrowed words and variants have no shape: precision over coverage.
/// </summary>
public static class CompositionVocabTranslator
{
    /// <param name="languageOf">The lexicon language id of a key (see <see cref="CompositionLanguage"/>), null when the key is not in the lexicon.</param>
    /// <param name="verbConsonants">The consonants of a Hebrew or Aramaic verb key, null when the key is not a verb.</param>
    public static CompositionVocabTranslation Translate(CompositionWriteBackSet set, Func<string, int?> languageOf, Func<string, string?> verbConsonants)
    {
        if (set.Source == StrongsComposition.SourceVocab)
        {
            return Skip(CompositionVocabSkip.FromVocab);
        }

        if (set.Outcome is not (StrongsComposition.Links or StrongsComposition.Primitive))
        {
            return Skip(CompositionVocabSkip.OutcomeNoRoot);
        }

        if (languageOf(set.Key) is not { } language)
        {
            return Skip(CompositionVocabSkip.RootNotInLexicon);
        }

        if (set.Parts.Any(p => p.Hedged))
        {
            return Skip(CompositionVocabSkip.Hedged);
        }

        return CompositionLanguage.IsGreek(language)
            ? TranslateGreek(set, languageOf)
            : TranslateHebrew(set, language, languageOf, verbConsonants);
    }

    private static CompositionVocabTranslation TranslateGreek(CompositionWriteBackSet set, Func<string, int?> languageOf)
    {
        if (set.Outcome == StrongsComposition.Primitive)
        {
            return set.Parts.Count == 0 ? Shape([], set.Key, null, true) : Skip(CompositionVocabSkip.NoVocabShape);
        }

        var parts = set.Parts.OrderBy(p => p.Position).ToList();

        if (parts.Count == 0 || parts.Any(p => p.Kind is not (StrongsComposition.KindPrefix or StrongsComposition.KindStem or StrongsComposition.KindDerivedFrom)))
        {
            return Skip(CompositionVocabSkip.NoVocabShape);
        }

        var prefixes = parts.TakeWhile(p => p.Kind == StrongsComposition.KindPrefix).ToList();
        var rest = parts.Skip(prefixes.Count).ToList();

        // prefix* stem, or one derivedFrom: nothing else has a vocab shape
        var expected = prefixes.Count > 0 ? StrongsComposition.KindStem : StrongsComposition.KindDerivedFrom;

        if (rest.Count != 1 || rest[0].Kind != expected)
        {
            return Skip(CompositionVocabSkip.NoVocabShape);
        }

        if (prefixes.Any(p => !VocabRootPrefill.IsPrepositionKey(p.ComponentKey)))
        {
            return Skip(CompositionVocabSkip.NotAPreposition);
        }

        var rootKey = rest[0].ComponentKey;

        if (rootKey is null)
        {
            return Skip(CompositionVocabSkip.NoVocabShape);
        }

        if (languageOf(rootKey) is not { } rootLanguage)
        {
            return Skip(CompositionVocabSkip.RootNotInLexicon);
        }

        if (!CompositionLanguage.IsGreek(rootLanguage))
        {
            return Skip(CompositionVocabSkip.RootLanguage);
        }

        if (rootKey == set.Key || prefixes.Any(p => p.ComponentKey == set.Key || p.ComponentKey == rootKey))
        {
            return Skip(CompositionVocabSkip.SelfReference);
        }

        return Shape(prefixes.Select(p => p.ComponentKey!).ToList(), rootKey, null, false);
    }

    private static CompositionVocabTranslation TranslateHebrew(CompositionWriteBackSet set, int language, Func<string, int?> languageOf, Func<string, string?> verbConsonants)
    {
        if (set.Outcome == StrongsComposition.Primitive)
        {
            if (set.Parts.Count != 0)
            {
                return Skip(CompositionVocabSkip.NoVocabShape);
            }

            // only a verb is a root of its own; a primitive noun has no root row
            return verbConsonants(set.Key) is { } own ? Shape([], set.Key, own, true) : Skip(CompositionVocabSkip.NotAVerb);
        }

        if (set.Parts.Count != 1 || set.Parts[0].Kind != StrongsComposition.KindRoot)
        {
            return Skip(CompositionVocabSkip.NoVocabShape);
        }

        var part = set.Parts[0];

        if (!string.IsNullOrWhiteSpace(part.ComponentKey))
        {
            if (part.ComponentKey == set.Key)
            {
                return Skip(CompositionVocabSkip.SelfReference);
            }

            if (languageOf(part.ComponentKey) is not { } rootLanguage)
            {
                return Skip(CompositionVocabSkip.RootNotInLexicon);
            }

            // same as the vocab sync: an Aramaic word may point at a Hebrew root, nothing else crosses
            if (rootLanguage != language && !(language == CompositionLanguage.Aramaic && rootLanguage == CompositionLanguage.Hebrew))
            {
                return Skip(CompositionVocabSkip.RootLanguage);
            }

            return verbConsonants(part.ComponentKey) is { } letters ? Shape([], part.ComponentKey, letters, false) : Skip(CompositionVocabSkip.NotAVerb);
        }

        var consonants = string.IsNullOrWhiteSpace(part.ComponentForm) ? string.Empty : VocabRootPrefill.Consonants(part.ComponentForm);

        return consonants.Length is < CompositionAnswerValidator.MinHebrewRootLetters or > CompositionAnswerValidator.MaxHebrewRootLetters
            ? Skip(CompositionVocabSkip.RootLetters)
            : Shape([], null, consonants, false);
    }

    private static CompositionVocabTranslation Shape(IReadOnlyList<string> prefixKeys, string? rootKey, string? letters, bool simple) =>
        new(new CompositionRootShape(prefixKeys, rootKey, letters, simple), null);

    private static CompositionVocabTranslation Skip(string reason) => new(null, reason);
}

public enum CompositionVocabAction
{
    /// <summary>The vocab entry has no root row: written.</summary>
    Insert,

    /// <summary>The root differs and the set was decided by a human: written (never over a <c>manual</c> root).</summary>
    Replace,

    /// <summary>The vocab root already says the same.</summary>
    Unchanged,

    /// <summary>The root differs and may not be changed here: listed for the maintainer.</summary>
    Conflict,
}

/// <summary>The decision of <see cref="CompositionVocabComparer"/>: the action, the origin a write gets and the reason of a conflict.</summary>
public sealed record CompositionVocabDecision(CompositionVocabAction Action, string? Origin = null, string? Reason = null);

/// <summary>
/// Pure compare table of the write-back (07-vocab.md, section 4): no root row = insert (origin by set source: human = manual, ai = agent, text-parse = prefill);
/// same prefix keys and root = nothing; a different root of origin <c>manual</c> is never touched (conflict); a different root and a <c>human</c> set = replace;
/// a different root and any other source = conflict. A set of the source <c>vocab</c> is never written back (the translator skips it).
/// </summary>
public static class CompositionVocabComparer
{
    public const string ConflictManual = "the vocab root is manual";
    public const string ConflictOther = "the vocab root differs and the set is not human";

    public static CompositionVocabDecision Decide(string source, CompositionRootShape shape, CompositionExistingRoot? existing)
    {
        if (existing is null)
        {
            return new CompositionVocabDecision(CompositionVocabAction.Insert, OriginOf(source));
        }

        if (Same(shape, existing))
        {
            return new CompositionVocabDecision(CompositionVocabAction.Unchanged);
        }

        if (existing.Origin == VocabCompositionTranslator.Manual)
        {
            return new CompositionVocabDecision(CompositionVocabAction.Conflict, Reason: ConflictManual);
        }

        return source == StrongsComposition.SourceHuman
            ? new CompositionVocabDecision(CompositionVocabAction.Replace, VocabCompositionTranslator.Manual)
            : new CompositionVocabDecision(CompositionVocabAction.Conflict, Reason: ConflictOther);
    }

    /// <summary>The origin of a new vocab root row for a composition source; null for the source <c>vocab</c> and unknown ones.</summary>
    public static string? OriginOf(string source) => source switch
    {
        StrongsComposition.SourceHuman => VocabCompositionTranslator.Manual,
        StrongsComposition.SourceAi => VocabCompositionTranslator.Agent,
        StrongsComposition.SourceTextParse => VocabCompositionTranslator.Prefill,
        _ => null,
    };

    /// <summary>Same prefix keys in order and the same root: by key, or a root row without key and the same consonants as the verb.</summary>
    public static bool Same(CompositionRootShape shape, CompositionExistingRoot existing)
    {
        if (!shape.PrefixKeys.SequenceEqual(existing.PrefixKeys, StringComparer.Ordinal))
        {
            return false;
        }

        if (shape.RootKey is not null && existing.RootKey == shape.RootKey)
        {
            return true;
        }

        // a Hebrew root without a verb key: the same consonants are the same root (it only lacks the key)
        return shape.RootLetters is not null
            && existing.RootKey is null
            && VocabText.Normalize(existing.RootText) == VocabText.Normalize(shape.RootLetters);
    }
}
