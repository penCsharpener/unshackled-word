using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Elberfelder.GetStrongsSummary;

namespace UnshackledWord.Application.Features.StrongsGerman;

/// <summary>
/// Builds the English/German text blocks of the Strong's summary (roadmap 0036). Pure. The display rule stays with the frontend, this only decides what a caller may
/// see: the approved German for everybody, a proposal only for maintainers (<c>includeProposals</c>).
/// </summary>
public static class StrongsGermanTextView
{
    /// <summary>Longest English lexicon text sent (the review dialog uses the same limit); p95 of the STEP texts is about 900 characters, the longest about 7000.</summary>
    public const int MaxLexiconLength = 3000;

    /// <summary>
    /// One text block, or null when there is neither English nor a German text the caller may see. <paramref name="rawEnglish"/> is the stored English value: its hash
    /// decides <see cref="StrongsTextResponse.GermanOutdated"/>; <paramref name="english"/> is what is shown.
    /// </summary>
    public static StrongsTextResponse? Build(string? rawEnglish, string? english, bool englishTruncated, StrongsGermanTextDbo? approved, StrongsGermanTextDbo? proposed,
        bool includeProposals)
    {
        var shown = approved ?? (includeProposals ? proposed : null);
        var hasEnglish = !string.IsNullOrWhiteSpace(english);
        if (!hasEnglish && shown is null)
        {
            return null;
        }

        var currentHash = StrongsGermanText.HashSource(rawEnglish);
        return new StrongsTextResponse
        {
            English = hasEnglish ? english : null,
            EnglishTruncated = hasEnglish && englishTruncated ? true : null,
            German = shown?.Text,
            GermanStatus = shown?.Status,
            GermanSource = shown?.Source,
            GermanOutdated = shown?.SourceHash is not null && currentHash is not null && shown.SourceHash != currentHash ? true : null,
            ProposalPending = includeProposals && approved is not null && proposed is not null ? true : null,
            ProposedGerman = includeProposals && approved is not null ? proposed?.Text : null,
        };
    }

    /// <summary>The STEP lexicon block of <paramref name="entry"/>: English markup-free with line breaks, shortened to <see cref="MaxLexiconLength"/>.</summary>
    public static StrongsTextResponse? BuildLexicon(LexiconEntry entry, IReadOnlyList<StrongsGermanTextDbo> rows, bool includeProposals)
    {
        var key = StrongsGermanText.LexiconKey(entry.LanguageId, entry.Number, entry.Extra);
        var (english, truncated) = LexiconTextCleaner.CleanLines(entry.Lexicon, MaxLexiconLength);
        var block = Build(entry.Lexicon, english, truncated, Find(rows, key, StrongsGermanText.KindLexicon, StrongsGermanText.Approved),
            Find(rows, key, StrongsGermanText.KindLexicon, StrongsGermanText.Proposed), includeProposals);
        if (block is not null)
        {
            block.Key = key;
        }

        return block;
    }

    /// <summary>The dictionary block: one text block per part (each null when empty), or null when no part has text.</summary>
    public static StrongsDictionaryTextsResponse? BuildDictionary(StrongsDictionaryEntry entry, IReadOnlyList<StrongsGermanTextDbo> rows, bool includeProposals)
    {
        StrongsTextResponse? Part(string kind, string? value)
        {
            var english = value?.Trim();
            return Build(value, english, false, Find(rows, entry.Key, kind, StrongsGermanText.Approved), Find(rows, entry.Key, kind, StrongsGermanText.Proposed),
                includeProposals);
        }

        var response = new StrongsDictionaryTextsResponse
        {
            Key = entry.Key,
            Derivation = Part(StrongsGermanText.KindDerivation, entry.Derivation),
            StrongsDef = Part(StrongsGermanText.KindStrongsDef, entry.StrongsDef),
            KjvDef = Part(StrongsGermanText.KindKjvDef, entry.KjvDef),
        };

        return response.Derivation is null && response.StrongsDef is null && response.KjvDef is null ? null : response;
    }

    private static StrongsGermanTextDbo? Find(IReadOnlyList<StrongsGermanTextDbo> rows, string key, string kind, string status) =>
        rows.FirstOrDefault(r => r.Key == key && r.Kind == kind && r.Status == status);
}
