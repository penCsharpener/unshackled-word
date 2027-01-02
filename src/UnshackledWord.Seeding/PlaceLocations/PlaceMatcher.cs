using System.Text.RegularExpressions;

namespace UnshackledWord.Seeding.PlaceLocations;

/// <summary>A place of STEP; <see cref="Key"/> is its name with the first reference, <see cref="Verses"/> are reference ids in English counting.</summary>
public sealed record StepPlace(string Key, string Name, string OpenBibleName, string Strongs, IReadOnlyCollection<int> Verses);

public enum PlaceSkipReason
{
    /// <summary>The dataset has no place with STEP's key or name.</summary>
    NoCandidate,

    /// <summary>The place linked by key is another one than the place STEP names.</summary>
    Contradiction,

    /// <summary>No candidate lists the verse.</summary>
    VerseNotListed,

    /// <summary>More than one candidate lists the verse.</summary>
    SeveralCandidates,

    /// <summary>Another STEP place claims the same dataset place in the verse.</summary>
    RivalClaim,

    /// <summary>Linked and in the same verse, but the names differ.</summary>
    NameDiffers,
}

public sealed record PlaceMatch(StepPlace Step, int Verse, GeoAncientPlace Place);

public sealed record PlaceSkip(StepPlace Step, int Verse, PlaceSkipReason Reason);

/// <summary>
/// Joins the places of STEP to those of OpenBible.info, one verse at a time (roadmap 0048, 04-matching.md): the sources cut places differently, so a match
/// for a whole place would put some verses on the wrong spot. Only certain pairs match, every other one is reported with its reason.
/// </summary>
public static partial class PlaceMatcher
{
    /// <summary>Raise it with every change of the matching or of what is stored: the next run of the step then imports again although the files are the same.</summary>
    public const int RuleVersion = 3;

    // Places both sources have but neither key nor name joins, each confirmed by the maintainer: STEP's key → the key the dataset links.
    // The verse and name rules still apply.
    private static readonly Dictionary<string, string> KeyExceptions = new(StringComparer.Ordinal)
    {
        ["Moab@Gen.19.37b"] = "Moab@Gen.36.35", // the dataset's "Moab 1"
    };

    public static (List<PlaceMatch> Matches, List<PlaceSkip> Skips) Match(IReadOnlyList<StepPlace> stepPlaces, IReadOnlyList<GeoAncientPlace> places)
    {
        var byKey = places.SelectMany(p => p.StepNames.Select(WithoutRange).Distinct().Select(key => (key, p))).ToLookup(x => x.key, x => x.p, StringComparer.Ordinal);
        var byName = places.ToLookup(p => p.Name, StringComparer.Ordinal);

        var linked = new List<PlaceMatch>();
        var skips = new List<PlaceSkip>();
        foreach (var step in stepPlaces)
        {
            var linkedByKey = byKey[KeyExceptions.GetValueOrDefault(step.Key, step.Key)].ToList();
            var linkedByName = byName[DisplayName(step.OpenBibleName)].ToList();
            var candidates = linkedByKey.Union(linkedByName).ToList();

            PlaceSkipReason? noMatch = candidates.Count == 0 ? PlaceSkipReason.NoCandidate
                : linkedByKey.Count == 1 && linkedByName.Count > 0 && !linkedByName.Contains(linkedByKey[0]) ? PlaceSkipReason.Contradiction
                : null;
            foreach (var verse in step.Verses.Distinct())
            {
                var listed = noMatch is null ? candidates.Where(c => c.Verses.Contains(verse)).ToList() : [];
                if (listed.Count == 1)
                {
                    linked.Add(new PlaceMatch(step, verse, listed[0]));
                }
                else
                {
                    skips.Add(new PlaceSkip(step, verse, noMatch ?? (listed.Count == 0 ? PlaceSkipReason.VerseNotListed : PlaceSkipReason.SeveralCandidates)));
                }
            }
        }

        var matches = new List<PlaceMatch>();
        foreach (var claims in linked.GroupBy(m => (m.Place.Id, m.Verse)))
        {
            var rivals = claims.Count() > 1;
            foreach (var claim in claims)
            {
                if (rivals || !NamesAgree(claim.Step, claim.Place))
                {
                    skips.Add(new PlaceSkip(claim.Step, claim.Verse, rivals ? PlaceSkipReason.RivalClaim : PlaceSkipReason.NameDiffers));
                }
                else
                {
                    matches.Add(claim);
                }
            }
        }

        return (matches, skips);
    }

    private static bool NamesAgree(StepPlace step, GeoAncientPlace place)
    {
        var name = Normalize(place.Name);

        return place.Name == DisplayName(step.OpenBibleName) || (name.Length > 0 && (name == Normalize(step.OpenBibleName) || name == Normalize(step.Name)));
    }

    private static string DisplayName(string name) => name.Replace('_', ' ').Trim();

    // "Kanah_1" and "Kanah 2" are one name, as are "Mount Nebo" and "Nebo_Mount"
    private static string Normalize(string name)
    {
        var text = Mount().Replace(TrailingNumber().Replace(DisplayName(name), ""), "");

        return string.Concat(text.Where(char.IsLetter)).ToLowerInvariant();
    }

    // "Dan@Gen.14.14-Amo" → "Dan@Gen.14.14"; the name itself may hold a hyphen
    private static string WithoutRange(string key) => Range().Replace(key, "$1");

    [GeneratedRegex("(@[^-]*)-.*$")]
    private static partial Regex Range();

    [GeneratedRegex(@"\s*\d+$")]
    private static partial Regex TrailingNumber();

    [GeneratedRegex(@"\bmount\b", RegexOptions.IgnoreCase)]
    private static partial Regex Mount();
}
