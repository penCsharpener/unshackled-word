using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Vocab;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.Models.Vocab;

namespace UnshackledWord.Application.Features.Composition.Sync;

/// <summary>
/// One key with the vocab root information that applies to it (roadmap 0034.10). <see cref="MainKey"/> is the key of the vocab entry that has the root row;
/// it equals <see cref="Key"/> except for a variant key of the same entry (<c>G3004H</c> beside <c>G3004G</c>) that has the same normalized spelling.
/// </summary>
public sealed record VocabCompositionRoot(
    string Key,
    string MainKey,
    string Lang,
    string Origin,
    string? RootKey,
    string? RootLetters,
    string? Prefixes,
    IReadOnlyList<string> PrefixKeys);

/// <summary>Why a vocab row is not translated. The text is shown in the job result (English, like the other seed reports).</summary>
public static class VocabCompositionSkip
{
    public const string KeyNotInLexicon = "key not in lexicon";
    public const string LanguageMismatch = "vocab language does not match the lexicon language";
    public const string UnknownOrigin = "unknown root origin";
    public const string PrefixUnresolved = "prefixes without keys";
    public const string PrefixInvalid = "prefix key not a preposition in the lexicon";
    public const string RootWithoutKey = "root without a Strong's key";
    public const string RootNotInLexicon = "root key not in lexicon";
    public const string RootLanguage = "root key of another language";
    public const string RootLetters = "root letters are not 2 to 4 Hebrew consonants";
    public const string RootIsSelf = "root is the word itself with prefixes";
    public const string SelfReference = "root or prefix is the word itself";
    public const string AgentPrimitive = "root of the AI is the word itself (not proof of a primitive)";
    public const string Cycle = "would close a cycle with confirmed sets";
    public const string HigherSource = "a human or confirmed AI set exists";
    public const string KeptConfirmedVocab = "a confirmed vocab set exists, the new root is only a proposal";
    public const string ProposalPending = "a proposed set of another source is waiting for review";
    public const string PrimitiveDiffers = "the text parse says something other than primitive";
}

/// <summary>A translated vocab row: the set the composition tables would hold. <see cref="Status"/> is <c>confirmed</c> for prefill/manual roots, <c>proposed</c> for roots of the AI.</summary>
public sealed record VocabCompositionPlan(string Key, string Status, string Outcome, IReadOnlyList<CompositionPlanPart> Parts)
{
    public CompositionExistingSet AsSet() => new(StrongsComposition.SourceVocab, Outcome, Parts.Select(p => new CompositionExistingPart(p.ComponentKey, p.ComponentForm, p.Kind)).ToList());
}

/// <summary>The result of <see cref="VocabCompositionTranslator.Translate"/>: a plan or the reason for no row.</summary>
public sealed record VocabCompositionTranslation(VocabCompositionPlan? Plan, string? SkipReason);

/// <summary>
/// Pure translation of a vocab root row into a composition set (docs/roadmaps/0034-word-composition/07-vocab.md, section 1). Precision over coverage: anything
/// that is not certain (a prefix without a key, a root without a key, a key outside the lexicon, a root of the AI that only equals the word) gives no row.
/// </summary>
public static class VocabCompositionTranslator
{
    public const string Prefill = "prefill";
    public const string Manual = "manual";
    public const string Agent = "agent";

    /// <param name="languageOf">The lexicon language id of a key (see <see cref="CompositionLanguage"/>), null when the key is not in the lexicon.</param>
    public static VocabCompositionTranslation Translate(VocabCompositionRoot root, Func<string, int?> languageOf)
    {
        if (languageOf(root.Key) is not { } language)
        {
            return Skip(VocabCompositionSkip.KeyNotInLexicon);
        }

        var greek = CompositionLanguage.IsGreek(language);

        if (root.Lang != (greek ? "G" : "H"))
        {
            return Skip(VocabCompositionSkip.LanguageMismatch);
        }

        var status = root.Origin switch
        {
            Prefill or Manual => StrongsComposition.Confirmed,
            Agent => StrongsComposition.Proposed,
            _ => null,
        };

        if (status is null)
        {
            return Skip(VocabCompositionSkip.UnknownOrigin);
        }

        return greek ? TranslateGreek(root, status, languageOf) : TranslateHebrew(root, status, language, languageOf);
    }

    private static VocabCompositionTranslation TranslateGreek(VocabCompositionRoot root, string status, Func<string, int?> languageOf)
    {
        var hasPrefix = root.PrefixKeys.Count > 0;

        if (!hasPrefix && !string.IsNullOrWhiteSpace(root.Prefixes))
        {
            // the prefix text could not be resolved to keys: not "no prefix", so the word is neither derived nor primitive as far as vocab knows
            return Skip(VocabCompositionSkip.PrefixUnresolved);
        }

        if (string.IsNullOrWhiteSpace(root.RootKey))
        {
            return Skip(VocabCompositionSkip.RootWithoutKey);
        }

        if (languageOf(root.RootKey) is not { } rootLanguage)
        {
            return Skip(VocabCompositionSkip.RootNotInLexicon);
        }

        if (!CompositionLanguage.IsGreek(rootLanguage))
        {
            return Skip(VocabCompositionSkip.RootLanguage);
        }

        if (root.RootKey == root.MainKey)
        {
            if (hasPrefix)
            {
                return Skip(VocabCompositionSkip.RootIsSelf);
            }

            // a Greek word that is its own root: only a reviewed root (prefill/manual) counts as "primitive"
            return status == StrongsComposition.Confirmed ? Plan(root.Key, status, StrongsComposition.Primitive, []) : Skip(VocabCompositionSkip.AgentPrimitive);
        }

        if (root.Key == root.RootKey)
        {
            return Skip(VocabCompositionSkip.SelfReference);
        }

        var parts = new List<CompositionPlanPart>();

        foreach (var prefix in root.PrefixKeys)
        {
            var known = languageOf(prefix) is { } l && CompositionLanguage.IsGreek(l);

            if (!known || !(VocabRootPrefill.IsPrepositionKey(prefix) || prefix == CompositionAnswerValidator.EuPrefixKey))
            {
                return Skip(VocabCompositionSkip.PrefixInvalid);
            }

            if (prefix == root.Key || prefix == root.RootKey)
            {
                return Skip(VocabCompositionSkip.SelfReference);
            }

            parts.Add(new CompositionPlanPart(parts.Count + 1, prefix, null, StrongsComposition.KindPrefix, false));
        }

        parts.Add(new CompositionPlanPart(parts.Count + 1, root.RootKey, null, hasPrefix ? StrongsComposition.KindStem : StrongsComposition.KindDerivedFrom, false));

        return Plan(root.Key, status, StrongsComposition.Links, parts);
    }

    private static VocabCompositionTranslation TranslateHebrew(VocabCompositionRoot root, string status, int language, Func<string, int?> languageOf)
    {
        if (!string.IsNullOrWhiteSpace(root.RootKey))
        {
            if (root.RootKey == root.MainKey)
            {
                // the verb is its own root; a root of the AI that only equals the word says nothing about the word being primitive
                return status == StrongsComposition.Confirmed ? Plan(root.Key, status, StrongsComposition.Primitive, []) : Skip(VocabCompositionSkip.AgentPrimitive);
            }

            if (root.Key == root.RootKey)
            {
                return Skip(VocabCompositionSkip.SelfReference);
            }

            if (languageOf(root.RootKey) is not { } rootLanguage)
            {
                return Skip(VocabCompositionSkip.RootNotInLexicon);
            }

            // same as the validator: Hebrew and Aramaic words have a root of their own language, an Aramaic word may point at a Hebrew root
            if (rootLanguage != language && !(language == CompositionLanguage.Aramaic && rootLanguage == CompositionLanguage.Hebrew))
            {
                return Skip(VocabCompositionSkip.RootLanguage);
            }

            return Plan(root.Key, status, StrongsComposition.Links, [new CompositionPlanPart(1, root.RootKey, null, StrongsComposition.KindRoot, false)]);
        }

        var letters = string.IsNullOrWhiteSpace(root.RootLetters) ? string.Empty : VocabRootPrefill.Consonants(root.RootLetters);

        if (string.IsNullOrEmpty(root.RootLetters))
        {
            return Skip(VocabCompositionSkip.RootWithoutKey);
        }

        if (letters.Length is < CompositionAnswerValidator.MinHebrewRootLetters or > CompositionAnswerValidator.MaxHebrewRootLetters)
        {
            return Skip(VocabCompositionSkip.RootLetters);
        }

        return Plan(root.Key, status, StrongsComposition.Links, [new CompositionPlanPart(1, null, letters, StrongsComposition.KindRoot, false)]);
    }

    private static VocabCompositionTranslation Plan(string key, string status, string outcome, IReadOnlyList<CompositionPlanPart> parts) =>
        new(new VocabCompositionPlan(key, status, outcome, parts), null);

    private static VocabCompositionTranslation Skip(string reason) => new(null, reason);
}
