namespace UnshackledWord.Application.Features.Speakers.AiRun;

public static class SpeakerSuggestion
{
    /// <summary>The one speaker whose German name, English name or key is <paramref name="name"/>; null when none or several are.</summary>
    public static int? ByName(string? name, IEnumerable<SpeakerRow> speakers)
    {
        if (name is null)
        {
            return null;
        }

        var matches = speakers.Where(s => new[] { s.NameDe, s.NameEn, s.Key }.Contains(name, StringComparer.OrdinalIgnoreCase)).Take(2).ToList();

        return matches.Count == 1 ? matches[0].Id : null;
    }
}
