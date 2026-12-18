using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>
/// The paradigm family of a decoded code (<c>LemmaForms."ParadigmGroup"</c>, roadmap 0037, 04-paradigms.md): which kind of table a form goes into.
/// <see cref="Of"/> returns null when the keys a table needs are missing; such words are skipped by the rebuild, not guessed.
/// </summary>
public static class ParadigmGroup
{
    public const string Finite = "finite";
    public const string Imperative = "imperative";
    public const string Infinitive = "infinitive";
    public const string Participle = "participle";
    public const string Nominal = "nominal";
    public const string Pronoun = "pronoun";
    public const string Article = "article";
    public const string Indeclinable = "indeclinable";

    public static IReadOnlyList<string> All { get; } = [Finite, Imperative, Infinitive, Participle, Nominal, Pronoun, Article, Indeclinable];

    public static string? Of(MorphologyKeys keys) => keys.PartOfSpeech switch
    {
        MorphologyKey.Verb when keys.HebrewForm is not null => OfHebrewVerb(keys),
        MorphologyKey.Verb => OfGreekVerb(keys),
        MorphologyKey.Noun or MorphologyKey.Adjective when keys.Number is not null => Nominal,
        MorphologyKey.NounProper => keys.Number is null ? Indeclinable : Nominal,
        MorphologyKey.Article when keys.Number is not null => Article,
        MorphologyKey.Pronoun when keys.Number is not null => Pronoun,
        MorphologyKey.Adverb or MorphologyKey.Conjunction or MorphologyKey.Preposition or MorphologyKey.Particle or MorphologyKey.Interjection
            or MorphologyKey.Indeclinable => Indeclinable,
        _ => null,
    };

    /// <summary>Robinson verbs: tense and voice always; finite and imperative need person and number, participles case, number and gender.</summary>
    private static string? OfGreekVerb(MorphologyKeys keys)
    {
        if (keys.Tense is null || keys.Voice is null)
        {
            return null;
        }

        var personal = keys.Person is not null && keys.Number is not null;
        return keys.Mood switch
        {
            MorphologyKey.Indicative or MorphologyKey.Subjunctive or MorphologyKey.Optative when personal => Finite,
            MorphologyKey.Imperative when personal => Imperative,
            MorphologyKey.Infinitive => Infinitive,
            MorphologyKey.Participle when keys.Case is not null && keys.Number is not null && keys.Gender is not null => Participle,
            _ => null,
        };
    }

    /// <summary>Hebrew/Aramaic verbs (roadmap 0037.5): the conjugation decides; the stem is needed for every table.</summary>
    private static string? OfHebrewVerb(MorphologyKeys keys)
    {
        if (keys.Stem is null)
        {
            return null;
        }

        return keys.HebrewForm switch
        {
            MorphologyKey.InfinitiveAbsolute or MorphologyKey.InfinitiveConstruct => Infinitive,
            MorphologyKey.ParticipleActive or MorphologyKey.ParticiplePassive => Participle,
            MorphologyKey.Imperative => Imperative,
            _ => Finite,
        };
    }
}
