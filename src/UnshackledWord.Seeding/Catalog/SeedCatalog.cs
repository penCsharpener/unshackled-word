using UnshackledWord.Domain.WebApi.Admin;
using UnshackledWord.Seeding.ColorLayers;
using UnshackledWord.Seeding.Composition;
using UnshackledWord.Seeding.Derived;
using UnshackledWord.Seeding.GrammarForms;
using UnshackledWord.Seeding.ElberfelderParser;
using UnshackledWord.Seeding.AiMappingImport;
using UnshackledWord.Seeding.Macula;
using UnshackledWord.Seeding.Morphology;
using UnshackledWord.Seeding.PrintLayouts;
using UnshackledWord.Seeding.OpenScriptures;
using UnshackledWord.Seeding.RevisionSeed;
using UnshackledWord.Seeding.SBL;
using UnshackledWord.Seeding.PlaceLocations;
using UnshackledWord.Seeding.Speakers;
using UnshackledWord.Seeding.StatisticalRestorationGnt;
using UnshackledWord.Seeding.StepBible;
using UnshackledWord.Seeding.StepBible.StrongsToText;
using UnshackledWord.Seeding.StrongsGerman;
using UnshackledWord.Seeding.SttsSeed;
using UnshackledWord.Seeding.Swete;
using UnshackledWord.Seeding.Tsk;

namespace UnshackledWord.Seeding.Catalog;

/// <summary>
/// Every step the setup page shows, in run order (roadmap 0031, 03-seed-catalog.md). The SeedDb CLI runs the steps with a runner in this order,
/// the page groups them by <see cref="SeedStep.Group"/>. Each step's <c>Requires</c> comes earlier in the list.
/// Every runnable step has its runner here; only the read-only row (books) has none.
/// </summary>
public static class SeedCatalog
{
    // the STEP files are requested from github.com/STEPBible/STEPBible-Data (raw/refs/heads/master), which redirects to raw.githubusercontent.com
    private const string StepHost = "github.com";
    private const string GithubHost = "github.com";

    public static readonly IReadOnlyList<SeedStep> Steps =
    [
        // base: wired in 0031.5
        Step("books", SetupGroups.Base, SetupSources.Migration, null, [], ["BibleBooks", "Languages"], wired: true, runnable: false),
        Step("stts", SetupGroups.Base, SetupSources.Assets, typeof(SttsSeedRunner), [], ["SttsTags"], wired: true),
        Step("revision-levels", SetupGroups.Base, SetupSources.Assets, typeof(RevisionLevelSeedRunner), [], ["Revisions"], wired: true),
        Step("elb1871-text", SetupGroups.Base, SetupSources.Assets, typeof(ElberfelderTextRunner), ["books"], ["Elb1871Words", "BibleVerseCountingMapping"], wired: true, resumable: false),
        Step("elb1871-verses", SetupGroups.Base, SetupSources.Assets, typeof(Elb1871VerseRunner), ["elb1871-text"], ["Elb1871Verses"], wired: true),

        // step: wired in 0031.7
        // other (0031.8): the runners gate on "table empty" (one transaction or one bulk insert per table), so an amber step is not resumable, except SBL (one gate per table)
        Step("morphology", SetupGroups.Other, SetupSources.Assets, typeof(MorphologySeedRunner), ["elb1871-text"], ["Elb1871Morphology"], wired: true, resumable: false),
        Step("tsk", SetupGroups.Other, SetupSources.Assets, typeof(TskRunner), ["books"], ["Tsk"], wired: true, resumable: false),
        // assets/seed/tsk/curations.csv is a change file that may not exist (then there is nothing to apply); applied only while TskCurations is empty
        Step("tsk-curation", SetupGroups.Other, SetupSources.Assets, typeof(TskCurationSeedRunner), ["tsk", "elb1871-text"], ["TskCurations"], wired: true, resumable: false, note: SetupNotes.NothingToImport),
        // the printed editions of the repo seed (roadmap 0040.14): where their pages begin; applied only while there is no edition, the files may be empty
        Step("print-layouts-seed", SetupGroups.Other, SetupSources.Assets, typeof(PrintLayoutSeedRunner), ["elb1871-text"], ["PrintLayouts"], wired: true, resumable: false, note: SetupNotes.NothingToImport),
        Step("sr-gnt", SetupGroups.Other, SetupSources.Download, typeof(SrRunner), ["books"], ["SrGntWords"], sourceHost: GithubHost, wired: true, resumable: false),
        Step("sbl", SetupGroups.Other, SetupSources.Download, typeof(SblRunner), ["books"], ["SblText", "SblApparatus"], sourceHost: GithubHost, wired: true),
        // GreekEditions (the edition catalog) is filled by migration 0047, so it is not a table of this step: it would turn an empty database amber
        Step("step-text", SetupGroups.Step, SetupSources.Download, typeof(StepDataBibleTextImporter), ["books"], ["StepGreekWords", "StepHebrewWords", "StepGreekWordEditions"], sourceHost: StepHost, wired: true),
        Step("step-strongs", SetupGroups.Step, SetupSources.Download, typeof(StepDataStrongsImporter), ["step-text"], ["StepUnifiedStrongs"], sourceHost: StepHost, wired: true),
        Step("step-morphology", SetupGroups.Step, SetupSources.Download, typeof(StepDataMorphologyImporter), ["step-text"], ["StepGreekMorphology", "StepHebrewMorphology"], sourceHost: StepHost, wired: true),
        Step("step-lexicon", SetupGroups.Step, SetupSources.Download, typeof(StepDataLexiconImporter), ["step-strongs"], ["StepPersonLexicon", "StepPersonLexiconRelations", "StepPlaceLexicon", "StepOtherLexicon", "StepNameForms"], sourceHost: StepHost, wired: true),
        Step("step-relationship", SetupGroups.Step, SetupSources.Download, typeof(StepDataRelationshipImporter), ["step-text"], ["StepHebrewWordsNormalized", "StepHebrewWordsNormalizedToHebrewWords"], sourceHost: StepHost, wired: true),
        // after the Hebrew normalization above: the Old Testament tokens come from StepHebrewWordsNormalized (roadmap 0027.2)
        Step("verse-similarity", SetupGroups.Derived, SetupSources.Assets, typeof(VerseSimilarityRunner), ["step-relationship"], ["VerseSimilarities"], wired: true),
        // Greek/Hebrew Strong's pairs of the same word, read from the STEP lexicon text (migration 0062); the table is replaced on every run
        Step("strongs-links", SetupGroups.Derived, SetupSources.Assets, typeof(StrongsLinkRunner), ["step-lexicon"], ["StrongsGreekHebrewLinks"], wired: true),
        // after the STEP download, which holds TVTMS (roadmap 0028.3)
        Step("lxx-text", SetupGroups.Other, SetupSources.Download, typeof(LxxTextImporter), ["step-text"], ["LxxVerses", "LxxWords"], sourceHost: GithubHost, wired: true, resumable: false),
        // the confirmed LXX tags and links of the repo seed (roadmap 0028.8); applied only while no tag is confirmed, links may be empty
        Step("lxx-tags", SetupGroups.Other, SetupSources.Assets, typeof(LxxTagSeedRunner), ["lxx-text"], ["LxxWordTags", "LxxHebrewLinks"], wired: true, note: SetupNotes.NothingToImport),
        // Strong's dictionaries of Open Scriptures (roadmap 0034.5): about 3 MB, pinned commit, cached in temp/SeedData/OpenScriptures
        Step("strongs-dictionary", SetupGroups.Other, SetupSources.Download, typeof(StrongsDictionaryImporter), ["books"], ["StrongsDictionary"], sourceHost: GithubHost, wired: true, resumable: false),
        // the confirmed and proposed word composition of the repo seed (roadmap 0034.4); the files may be empty, the import is idempotent
        Step("composition-seed", SetupGroups.Other, SetupSources.Assets, typeof(CompositionSeedRunner), ["books"], ["StrongsCompositionChecks", "StrongsCompositionLinks"], wired: true, note: SetupNotes.NothingToImport),
        // the speakers of the Bible text and the names of the downloaded data that mean them (roadmap 0041.2); an upsert, ids never change
        Step("speakers", SetupGroups.Other, SetupSources.Assets, typeof(SpeakerSeedRunner), ["books"], ["Speakers", "SpeakerSourceNames"], wired: true, rerunnable: true),
        // who says which STEP word (roadmap 0041.3): about 35 MB, pinned commits, cached in temp/SeedData/Speakers; rebuilt after every STEP word import; re-runnable so corrected names or merges apply (writes nothing when unchanged)
        Step("speaker-source", SetupGroups.Other, SetupSources.Download, typeof(SpeakerSourceImporter), ["step-text", "speakers"], ["SpeakerSourceWords", "SpeakerImports"], sourceHost: GithubHost, wired: true, rerunnable: true),
        // where the places of the Bible lie (roadmap 0048.1): about 15 MB of OpenBible.info, pinned commit, joined to the STEP places per verse; re-runnable so a new commit, STEP file or matching rule applies (writes nothing when unchanged)
        Step("place-locations", SetupGroups.Other, SetupSources.Download, typeof(PlaceLocationImporter), ["step-lexicon", "elb1871-text"], ["GeoPlaces", "GeoPlaceCandidates", "GeoPlaceVerses", "GeoImports"], sourceHost: GithubHost, wired: true, rerunnable: true),
        // our own speaker tags, run items and app speakers (roadmap 0041.9); the files may hold only their header, the import is idempotent
        Step("speaker-tags-seed", SetupGroups.Other, SetupSources.Assets, typeof(SpeakerTagSeedRunner), ["speaker-source"], ["SpeakerWordTags", "SpeakerRunItems"], wired: true, note: SetupNotes.NothingToImport),
        // the approved and proposed German Strong's texts of the repo seed (roadmap 0036); keyed by Strong's key, so no STEP data is needed; the file may be missing or empty
        Step("strongs-german-seed", SetupGroups.Other, SetupSources.Assets, typeof(StrongsGermanSeedRunner), ["books"], ["StrongsGermanTexts"], wired: true, note: SetupNotes.NothingToImport),
        // the added forms of the Grammatik page (roadmap 0037.6b); keyed by lemma key, so no STEP data is needed; the LemmaForms rows follow with the next forms rebuild
        Step("grammar-additions-seed", SetupGroups.Other, SetupSources.Assets, typeof(GrammarFormAdditionsSeedRunner), ["books"], ["LemmaFormAdditions"], wired: true, note: SetupNotes.NothingToImport),
        // the forms table of the Grammatik page (roadmap 0037.1/0037.5): a full rebuild like the SeedDb verb grammar-forms, after the STEP words, the LXX and the added forms it copies in
        Step("grammar-forms", SetupGroups.Derived, SetupSources.Assets, typeof(GrammarFormsRebuildRunner), ["step-text", "step-morphology", "step-lexicon", "lxx-tags", "grammar-additions-seed"], ["LemmaFormGroups", "LemmaForms", "LemmaFormRebuilds"], wired: true),
        // the confirmed and proposed German form glosses (roadmap 0037.8); keyed by lemma key, so no STEP data is needed; the file may be missing or empty
        Step("grammar-glosses-seed", SetupGroups.Other, SetupSources.Assets, typeof(GrammarFormGlossesSeedRunner), ["books"], ["LemmaFormGlosses"], wired: true, note: SetupNotes.NothingToImport),
        // word composition pre-fill from the Strong's dictionaries and Abbott-Smith (roadmap 0034.7): replaces only confirmed text-parse rows, never a higher source; also the strongs-dict Greek/Hebrew pairs
        Step("strongs-composition", SetupGroups.Derived, SetupSources.Assets, typeof(StrongsCompositionRunner), ["step-lexicon", "strongs-dictionary", "composition-seed"], ["StrongsCompositionChecks", "StrongsCompositionLinks"], wired: true, rerunnable: true),
        // MACULA syntax trees (roadmap 0033.3): about 104 MB of TSVs, so optional: group/all runs and the SeedDb CLI leave it out unless asked for; re-runnable so a corrected alignment applies (no reload on an unchanged commit)
        Step("macula", SetupGroups.Other, SetupSources.Download, typeof(MaculaImporter), ["books"], ["MaculaGreekTokens", "MaculaHebrewTokens"], sourceHost: GithubHost, wired: true, resumable: false, rerunnable: true, optional: true),
        Step("step-strongs-text", SetupGroups.Step, SetupSources.Download, typeof(StepStrongsImport), ["step-text", "elb1871-text"], ["StepStrongsToText"], sourceHost: StepHost, wired: true),
        Step("ai-mappings", SetupGroups.Other, SetupSources.Assets, typeof(AiMappingImportRunner), ["elb1871-text", "step-text"], ["Elb1871GreekMapping", "Elb1871HebrewMapping"], wired: true, resumable: false),
        // the colour layers a maintainer picked for the seed (roadmap 0044.11); the repo ships the files with their header only, the import is idempotent
        Step("color-layers-seed", SetupGroups.Other, SetupSources.Assets, typeof(ColorLayerSeedRunner), ["elb1871-text", "step-text", "ai-mappings"], ["ColorLayers"], wired: true, note: SetupNotes.NothingToImport),
        // an empty assets/seed/revision (levels only) has nothing to import; on filled tables the runner is the rolling update
        Step("revision-seed", SetupGroups.Other, SetupSources.Assets, typeof(RevisionSeedRunner), ["revision-levels", "ai-mappings"], ["RevisionVerses", "RevisionWords", "RevisionMapping"], wired: true, note: SetupNotes.NothingToImport),
        // the refresh of the six materialized views (DqWordFacts first, StatsVocabRenderings last); idempotent, so the one re-runnable step (0031.9)
        Step("stats-views", SetupGroups.Derived, SetupSources.Assets, typeof(StatsViewsRunner), ["ai-mappings", "morphology"], ["DqWordFacts", "StatsStrongsRenderings", "StatsStrongs", "StatsGermanLemma", "StatsGermanForms", "StatsVocabRenderings"], wired: true, rerunnable: true),
    ];

    public static SeedStep? Find(string key) => Steps.FirstOrDefault(s => s.Key == key);

    private static SeedStep Step(
        string key,
        string group,
        string source,
        Type? runner,
        string[] requires,
        string[] tables,
        string? sourceHost = null,
        bool resumable = true,
        bool wired = false,
        bool runnable = true,
        string? note = null,
        bool rerunnable = false,
        bool optional = false)
        => new(key, group, source, sourceHost, runner, [.. tables.Select(t => new SeedTable(t))], requires, resumable, wired, runnable, note, rerunnable, optional);
}
