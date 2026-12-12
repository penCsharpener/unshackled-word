using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.StrongsGerman;

/// <summary>Counts of one kind as the progress query returns them (no row for a kind without translatable text).</summary>
public sealed record StrongsGermanProgressRow(string Kind, int Translatable, int Approved, int Proposed, int Rejected);

/// <summary>The progress of the German Strong's texts (pure): every translatable kind in fixed order, outstanding per kind and the total.</summary>
public static class StrongsGermanProgress
{
    public const string TotalKind = "total";

    public static StrongsGermanProgressResponse Build(IEnumerable<StrongsGermanProgressRow> rows)
    {
        var byKind = rows.ToDictionary(r => r.Kind, StringComparer.Ordinal);
        var kinds = StrongsGermanSources.TranslatableKinds
            .Select(kind => byKind.TryGetValue(kind, out var row) ? Counts(row) : Counts(new StrongsGermanProgressRow(kind, 0, 0, 0, 0)))
            .ToList();
        var total = Counts(new StrongsGermanProgressRow(TotalKind, kinds.Sum(k => k.Translatable), kinds.Sum(k => k.Approved), kinds.Sum(k => k.Proposed),
            kinds.Sum(k => k.Rejected)));

        return new StrongsGermanProgressResponse { Kinds = kinds, Total = total };
    }

    private static StrongsGermanProgressCounts Counts(StrongsGermanProgressRow row) => new()
    {
        Kind = row.Kind,
        Translatable = row.Translatable,
        Approved = row.Approved,
        Proposed = row.Proposed,
        Rejected = row.Rejected,
        Outstanding = Math.Max(0, row.Translatable - row.Approved - row.Proposed - row.Rejected),
    };
}
