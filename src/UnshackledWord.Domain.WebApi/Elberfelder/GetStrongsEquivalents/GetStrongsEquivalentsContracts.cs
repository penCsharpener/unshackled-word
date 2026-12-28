namespace UnshackledWord.Domain.WebApi.Elberfelder.GetStrongsEquivalents;

public sealed class GetStrongsEquivalentsRequest
{
    public string Strongs { get; set; } = string.Empty;
}

/// <summary>
/// The Septuagint equivalents of one Strong's number with counts (roadmap 0043.6): Greek numbers for a Hebrew one and the other way round. Counted is the main
/// word of each Hebrew word only. No items: nothing to show (function word, no certain match, MACULA not imported, unknown number).
/// </summary>
public sealed class GetStrongsEquivalentsResponse
{
    /// <summary>Normalized; a Greek number without its variant letter, because MACULA does not tell variants apart.</summary>
    public string Strongs { get; set; } = string.Empty;

    /// <summary>Language of <see cref="Strongs"/>: <c>hebrew</c> or <c>greek</c>. The items are in the other one.</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>Most frequent first.</summary>
    public List<StrongsEquivalentResponse> Items { get; set; } = [];

    /// <summary>
    /// Hebrew number only: its occurrences in the Old Testament, equal to all item counts plus <see cref="WithoutStrongs"/> and <see cref="WithoutResult"/>.
    /// </summary>
    public int? OccurrenceCount { get; set; }

    /// <summary>Hebrew number only: the Greek word is certain, but its number is unknown.</summary>
    public int? WithoutStrongs { get; set; }

    /// <summary>Hebrew number only: no certain match. Does not mean that the Septuagint leaves the word out.</summary>
    public int? WithoutResult { get; set; }
}

public sealed class StrongsEquivalentResponse
{
    public string Strongs { get; set; } = string.Empty;
    public string? Lemma { get; set; }
    public string? Transliteration { get; set; }

    /// <summary>English gloss of the STEP lexicon.</summary>
    public string? Gloss { get; set; }

    public int Count { get; set; }
    public int VerseCount { get; set; }
}
