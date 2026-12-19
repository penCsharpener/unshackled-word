using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms.Glosses;

/// <summary>
/// The selection of a <c>form-gloss</c> run (roadmap 0037.7): language and optional part of speech of the lemma groups, most frequent first. The run row stores it in
/// <c>AgentRuns.BibleBookId</c> as <c>language × 100 + part of speech index</c> (0 = every part of speech), so resume selects the same groups again
/// (like <c>vocab-form</c>/<c>vocab-root</c> store the course id and <c>composition</c> the language there). Stored runs depend on the order of
/// <see cref="Languages"/> and <see cref="PartsOfSpeech"/>: append new entries at the end only.
/// </summary>
public sealed record FormGlossSelection(string Language, string? PartOfSpeech)
{
    public static readonly IReadOnlyList<string> Languages = ["grc", "hbo", "arc"];

    public static readonly IReadOnlyList<string> PartsOfSpeech =
    [
        MorphologyKey.Verb, MorphologyKey.Noun, MorphologyKey.NounProper, MorphologyKey.Adjective, MorphologyKey.Adverb, MorphologyKey.Pronoun,
        MorphologyKey.Preposition, MorphologyKey.Conjunction, MorphologyKey.Particle, MorphologyKey.Interjection, MorphologyKey.Article,
    ];

    /// <summary>Null with an error for an unknown language or part of speech.</summary>
    public static FormGlossSelection? TryCreate(string? language, string? partOfSpeech, out string? error)
    {
        var lang = (language ?? string.Empty).Trim().ToLowerInvariant();
        var pos = string.IsNullOrWhiteSpace(partOfSpeech) ? null : partOfSpeech.Trim();

        if (!Languages.Contains(lang))
        {
            error = "language must be grc, hbo or arc.";
            return null;
        }

        if (pos is not null && !PartsOfSpeech.Contains(pos))
        {
            error = $"partOfSpeech must be one of {string.Join(", ", PartsOfSpeech)} (or empty for all).";
            return null;
        }

        error = null;
        return new FormGlossSelection(lang, pos);
    }

    public int Encode()
    {
        var language = Languages.ToList().IndexOf(Language) + 1;
        var pos = PartOfSpeech is null ? 0 : PartsOfSpeech.ToList().IndexOf(PartOfSpeech) + 1;

        return language * 100 + pos;
    }

    /// <summary>The selection of a stored run; null when the value does not decode.</summary>
    public static FormGlossSelection? Decode(int value)
    {
        var language = value / 100;
        var pos = value % 100;

        if (language < 1 || language > Languages.Count || pos > PartsOfSpeech.Count)
        {
            return null;
        }

        return new FormGlossSelection(Languages[language - 1], pos == 0 ? null : PartsOfSpeech[pos - 1]);
    }
}
