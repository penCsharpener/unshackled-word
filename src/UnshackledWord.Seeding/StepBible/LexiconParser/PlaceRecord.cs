using UnshackledWord.Domain.Models.BibleStructure;

namespace UnshackledWord.Seeding.StepBible.LexiconParser;

public sealed class PlaceRecord : ILexiconEntry<BibleEntity>
{
    public BibleEntity Entity { get; set; } = default!;
    public string? GoogleMapsLinks { get; set; }
    public string? PalOpenMapsLink { get; set; }
    public string? Note { get; set; }
    public string? Type { get; set; }
    public List<string> FormStrongs { get; } = [];
    public string? OriginalSpelling { get; set; }
    public BibleReference[] References { get; set; } = default!;

    /// <summary>STEP's key of the place without the range of its references, such as <c>Dan@Gen.14.14</c> for <c>Dan@Gen.14.14-Amo</c>.</summary>
    public string UniqueName { get; set; } = string.Empty;

    /// <summary>The name of the place at OpenBible.info, such as <c>Kanah_1</c>; empty when STEP names none.</summary>
    public string OpenBibleName { get; set; } = string.Empty;

    /// <summary>The references of all forms of the name; <see cref="References"/> holds those of the first form only.</summary>
    public HashSet<BibleReference> AllReferences { get; } = [];
    public string StepBibleLink { get; set; } = default!;

    public string? Briefest { get; set; }
    public string Brief { get; set; } = default!;
    public string Short { get; set; } = default!;
    public string Article { get; set; } = default!;
}
