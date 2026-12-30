using System.Text;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.Models.Settings;

namespace UnshackledWord.Infrastructure.Seed;

/// <summary>Where the repo seed lives (<c>assets/seed</c>) and how its files are named.</summary>
public sealed class SeedLayout
{
    public const int FormatVersion = 1;
    public const string ManifestFileName = "manifest.json";
    public const string MorphologyFolder = "morphology";
    public const string AnchorsFolder = "anchors";
    public const string ReportFolder = "seed-report";
    public const string MappingsFolder = "Elb1871Mappings";
    public const int MappingsFormat = 3;

    /// <summary>Revision seed (roadmap 0011.11), below the seed root: <c>revision/levels.csv</c>, <c>revision/verses/NN-Book.csv</c>, <c>revision/mapping/NN-Book.csv</c>.</summary>
    public const string RevisionFolder = "revision";
    public const string RevisionLevelsFile = "levels.csv";
    public const string RevisionVersesFolder = "verses";
    public const string RevisionMappingFolder = "mapping";

    /// <summary>Vocab seed (roadmap 0022.14), below the seed root: <c>vocab/entries.csv</c>, <c>vocab/keys.csv</c>, <c>vocab/meanings.csv</c>.</summary>
    public const string VocabFolder = "vocab";

    /// <summary>TSK curation change file (roadmap 0024.7), below the seed root: <c>tsk/curations.csv</c>.</summary>
    public const string TskFolder = "tsk";
    public const string TskCurationsFile = "curations.csv";
    public const string TskCurationsPath = TskFolder + "/" + TskCurationsFile;

    /// <summary>
    /// Printed editions (roadmap 0040.14), below the seed root: <c>print-layouts/editions.csv</c>, <c>pages.csv</c> (line count and column starts)
    /// and <c>breaks.csv</c> (paragraphs); where pages begin, never the text of an edition, no user.
    /// </summary>
    public const string PrintLayoutsFolder = "print-layouts";
    public const string PrintLayoutEditionsPath = PrintLayoutsFolder + "/editions.csv";
    public const string PrintLayoutPagesPath = PrintLayoutsFolder + "/pages.csv";
    public const string PrintLayoutBreaksPath = PrintLayoutsFolder + "/breaks.csv";

    /// <summary>LXX tag seed (roadmap 0028.8), below the seed root: <c>lxx/tags.csv</c>, <c>lxx/links.csv</c> (confirmed tags and Hebrew links, no Greek text, no user).</summary>
    public const string LxxFolder = "lxx";
    public const string LxxTagsPath = LxxFolder + "/tags.csv";
    public const string LxxLinksPath = LxxFolder + "/links.csv";

    /// <summary>Word composition seed (roadmap 0034.4), below the seed root: <c>composition/checks.csv</c>, <c>composition/links.csv</c> (confirmed rows, keyed by Strong's key).</summary>
    public const string CompositionFolder = "composition";
    public const string CompositionChecksPath = CompositionFolder + "/checks.csv";
    public const string CompositionLinksPath = CompositionFolder + "/links.csv";

    /// <summary>German Strong's texts (roadmap 0036), below the seed root: <c>strongs-german/texts.csv</c> (approved and proposed German texts, keyed by Strong's key and kind, no English).</summary>
    public const string StrongsGermanFolder = "strongs-german";
    public const string StrongsGermanTextsPath = StrongsGermanFolder + "/texts.csv";

    /// <summary>Added forms of the Grammatik page (roadmap 0037.6b), below the seed root: <c>grammar/form-additions.csv</c> (keyed by lemma key, code, suffix and form key).</summary>
    public const string GrammarFolder = "grammar";
    public const string GrammarFormAdditionsPath = GrammarFolder + "/form-additions.csv";

    /// <summary>Confirmed German form glosses of the Grammatik page (roadmap 0037.8): <c>grammar/form-glosses.csv</c> (keyed by lemma key, code and suffix).</summary>
    public const string GrammarFormGlossesPath = GrammarFolder + "/form-glosses.csv";

    /// <summary>Speakers (roadmap 0041.2), below the seed root: <c>speakers/speakers.csv</c> (CC0) and <c>speakers/source-names.csv</c> (MIT, Glyssen).</summary>
    public const string SpeakersFolder = "speakers";
    public const string SpeakersPath = SpeakersFolder + "/speakers.csv";
    public const string SpeakerSourceNamesPath = SpeakersFolder + "/source-names.csv";

    /// <summary>Own speaker layer (roadmap 0041.9, CC0): tags, items of the AI runs and speakers created in the app; no user, nothing of the downloaded data.</summary>
    public const string SpeakerTagsPath = SpeakersFolder + "/tags.csv";
    public const string SpeakerRunItemsPath = SpeakersFolder + "/run-items.csv";
    public const string AppSpeakersPath = SpeakersFolder + "/app-speakers.csv";

    /// <summary>Colour layers picked by a maintainer (roadmap 0044.11, CC0), below the seed root; keyed by <c>SeedKey</c>, no user and no time. No layer is shipped.</summary>
    public const string ColorLayersFolder = "color-layers";
    public const string ColorGroupsPath = ColorLayersFolder + "/groups.csv";
    public const string ColorLayersPath = ColorLayersFolder + "/layers.csv";
    public const string ColorStylesPath = ColorLayersFolder + "/styles.csv";
    public const string ColorSpansPath = ColorLayersFolder + "/spans.csv";
    public const string ColorBulkTagsPath = ColorLayersFolder + "/bulk-tags.csv";

    public static readonly UTF8Encoding Utf8NoBom = new(false);

    private readonly IFileService _fileService;
    private readonly DatabaseSeedSettings _settings;
    private readonly string? _seedRootOverride;

    public SeedLayout(IFileService fileService, DatabaseSeedSettings settings, string? seedRootOverride = null)
    {
        _fileService = fileService;
        _settings = settings;
        _seedRootOverride = seedRootOverride;
        SeedRoot = seedRootOverride ?? fileService.Combine(settings.SolutionAssetsPath, "seed");
    }

    /// <summary>Folder of the seed files; <c>assets/seed</c> unless the export is directed elsewhere.</summary>
    public string SeedRoot { get; }

    /// <summary>
    /// The mapping CSVs: <c>assets/Elb1871Mappings</c> (next to <c>assets/seed</c>, where they have always been) or, when the export is
    /// directed to another folder, <c>DIR/Elb1871Mappings</c>, so an experiment never overwrites the repo's files.
    /// </summary>
    public string MappingsRoot => _seedRootOverride is null
        ? _fileService.Combine(_settings.SolutionAssetsPath, MappingsFolder)
        : _fileService.Combine(SeedRoot, MappingsFolder);

    public string ManifestPath => _fileService.Combine(SeedRoot, ManifestFileName);

    public string ReportRoot => _fileService.Combine(_settings.SolutionTempPath, ReportFolder);

    public string BaseTextPath => _fileService.Combine(_settings.SolutionAssetsPath, _settings.Elberfelder1871TextFile);

    /// <summary>Seed-relative path with forward slashes, e.g. <c>morphology/01-Genesis.csv</c>, as written into the manifest.</summary>
    public static string RelativePath(string folder, int bookId) => $"{folder}/{BookFileName(bookId)}";

    /// <summary><c>01-Genesis.csv</c>: same naming as the files in <c>assets/Elb1871Mappings</c>.</summary>
    public static string BookFileName(int bookId) => $"{bookId:D2}-{BibleBook.AllBooks[bookId].Name}.csv";

    public string ResolveMapping(string fileName) => _fileService.Combine(MappingsRoot, fileName);

    /// <summary>Seed-relative path of a revision file, e.g. <c>revision/verses/01-Genesis.csv</c>; <paramref name="subFolder"/> null = directly in <c>revision</c>.</summary>
    public static string RevisionPath(string? subFolder, string fileName) => subFolder is null ? $"{RevisionFolder}/{fileName}" : $"{RevisionFolder}/{subFolder}/{fileName}";

    public string Resolve(string relativePath) => _fileService.Combine(SeedRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
