using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.Composition.Coverage;

/// <summary>The state counts of one lexicon language as the database returns them (one row per <c>LanguageId</c>).</summary>
public sealed record CompositionCoverageRow(int LanguageId, int Lexicon, int Links, int Primitive, int Foreign, int Unknown, int Proposed, int Unchecked, int OpenProposals);

/// <summary>Check rows per language, status and source.</summary>
public sealed record CompositionCoverageSourceRow(int LanguageId, string Status, string Source, int Keys);

/// <summary>Pure assembly of the coverage response (roadmap 0034.14): fixed language order, all four sources always listed, and the sum rule checked.</summary>
public static class CompositionCoverageBuilder
{
    private static readonly (int LanguageId, string Name)[] Languages =
    [
        (CompositionLanguage.Greek, "greek"),
        (CompositionLanguage.Hebrew, "hebrew"),
        (CompositionLanguage.Aramaic, "aramaic"),
    ];

    private static readonly string[] Sources =
    [
        StrongsComposition.SourceTextParse,
        StrongsComposition.SourceVocab,
        StrongsComposition.SourceAi,
        StrongsComposition.SourceHuman,
    ];

    public static CompositionCoverageResponse Build(IReadOnlyCollection<CompositionCoverageRow> rows, IReadOnlyCollection<CompositionCoverageSourceRow> sourceRows, int checkKeysOutsideLexicon)
    {
        var response = new CompositionCoverageResponse { CheckKeysOutsideLexicon = checkKeysOutsideLexicon };

        foreach (var (languageId, name) in Languages)
        {
            var row = rows.FirstOrDefault(r => r.LanguageId == languageId) ?? new CompositionCoverageRow(languageId, 0, 0, 0, 0, 0, 0, 0, 0);
            var sources = Sources
                .Select(source => new CompositionCoverageSource
                {
                    Source = source,
                    Confirmed = sourceRows.Where(s => s.LanguageId == languageId && s.Source == source && s.Status == StrongsComposition.Confirmed).Sum(s => s.Keys),
                    Proposed = sourceRows.Where(s => s.LanguageId == languageId && s.Source == source && s.Status == StrongsComposition.Proposed).Sum(s => s.Keys),
                })
                .ToList();

            response.Languages.Add(new CompositionCoverageLanguage
            {
                Language = name,
                Lexicon = row.Lexicon,
                Links = row.Links,
                Primitive = row.Primitive,
                Foreign = row.Foreign,
                Unknown = row.Unknown,
                Proposed = row.Proposed,
                Unchecked = row.Unchecked,
                OpenProposals = row.OpenProposals,
                Sources = sources,
            });
        }

        return response;
    }

    /// <summary>True when the six disjoint states add up to the lexicon size (the done-when of 0034.14).</summary>
    public static bool Adds(CompositionCoverageLanguage language) =>
        language.Links + language.Primitive + language.Foreign + language.Unknown + language.Proposed + language.Unchecked == language.Lexicon;
}
