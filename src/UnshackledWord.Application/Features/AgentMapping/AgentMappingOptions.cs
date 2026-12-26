using Microsoft.Extensions.Configuration;

namespace UnshackledWord.Application.Features.AgentMapping;

/// <summary>Settings of the agent mapping core, section <c>AgentMapping</c> (every value is optional).</summary>
public sealed class AgentMappingOptions
{
    public const string Section = "AgentMapping";

    /// <summary>Budget of the variable part of one package in estimated tokens (04-work-package.md: ~6,000).</summary>
    public int TokenBudget { get; init; } = 6000;

    /// <summary>Characters per estimated token for ASCII text; non-ASCII characters (Greek, Hebrew, umlauts) count double.</summary>
    public double CharsPerToken { get; init; } = 3.5;

    /// <summary>Hours until a package can no longer be submitted.</summary>
    public int PackageExpiryHours { get; init; } = 24;

    /// <summary>K of the lemma-to-Strongs statistics rule: confirmed links needed before a single candidate becomes a hint.</summary>
    public int MinConfirmations { get; init; } = 3;

    /// <summary>Confirmed links needed before a proper name counts as having a known German form.</summary>
    public int NameMinConfirmations { get; init; } = 1;

    /// <summary>Daily cap of stored verse proposals per MCP token (UTC day), key <c>AgentMapping:McpMaxProposalsPerTokenPerDay</c>.</summary>
    public int McpMaxProposalsPerTokenPerDay { get; init; } = 300;

    /// <summary>Most verses one <c>get_mapping_package</c> call may ask for, key <c>AgentMapping:McpMaxVersesPerPackageRequest</c>.</summary>
    public int McpMaxVersesPerPackageRequest { get; init; } = 30;

    public static AgentMappingOptions From(IConfiguration? configuration)
    {
        var defaults = new AgentMappingOptions();
        if (configuration is null)
        {
            return defaults;
        }

        return new AgentMappingOptions
        {
            TokenBudget = Int(configuration, nameof(TokenBudget), defaults.TokenBudget),
            CharsPerToken = double.TryParse(configuration[$"{Section}:{nameof(CharsPerToken)}"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var c) && c > 0 ? c : defaults.CharsPerToken,
            PackageExpiryHours = Int(configuration, nameof(PackageExpiryHours), defaults.PackageExpiryHours),
            MinConfirmations = Int(configuration, nameof(MinConfirmations), defaults.MinConfirmations),
            NameMinConfirmations = Int(configuration, nameof(NameMinConfirmations), defaults.NameMinConfirmations),
            McpMaxProposalsPerTokenPerDay = Int(configuration, nameof(McpMaxProposalsPerTokenPerDay), defaults.McpMaxProposalsPerTokenPerDay),
            McpMaxVersesPerPackageRequest = Int(configuration, nameof(McpMaxVersesPerPackageRequest), defaults.McpMaxVersesPerPackageRequest),
        };
    }

    private static int Int(IConfiguration configuration, string key, int fallback) =>
        int.TryParse(configuration[$"{Section}:{key}"], out var value) && value > 0 ? value : fallback;
}

public enum AgentMode
{
    /// <summary>Only German words without a mapping are asked; existing links are context (<c>fixed</c>).</summary>
    FillOpen,

    /// <summary>Everything is re-decided; existing human-confirmed links come back as hints.</summary>
    Redo,

    /// <summary>
    /// Roadmap 0018: links are fixed; only lemma, STTS, link role, Hebrew morpheme, part lemma and "subject pronoun → added word" are decided.
    /// Only verses with work (06-ai-runs.md) are sent.
    /// </summary>
    Lemma,

    /// <summary>
    /// Roadmap 0028.7: LXX words (Swete, Rahlfs numbering) get lemma, Strong's (TBESG), Robinson morphology and the Hebrew words they render.
    /// Packages and answers have their own shape (<see cref="Lxx.LxxAgentPackageBuilder"/>); proposals carry <c>Language = 'lxx'</c>.
    /// </summary>
    LxxTag,
}

public static class AgentModes
{
    /// <summary>The message of every mode validator.</summary>
    public const string ValidModesMessage = "mode must be redo, fill-open, lemma or lxx-tag.";

    public const string FillOpen = "fill-open";
    public const string Redo = "redo";
    public const string Lemma = "lemma";

    /// <summary>LXX tagging (roadmap 0028.7), prompt <c>lxx-tag-v2</c> (v1 until 0.13.18).</summary>
    public const string LxxTag = "lxx-tag";

    /// <summary>Run mode of the vocab dictionary-form fill (roadmap 0022.13); it has no <see cref="AgentMode"/> value, the vocab executor runs it.</summary>
    public const string VocabForm = "vocab-form";

    /// <summary>Run mode of the vocab root fill (roadmap 0030.4); like <see cref="VocabForm"/> it has no <see cref="AgentMode"/> value.</summary>
    public const string VocabRoot = "vocab-root";

    /// <summary>
    /// Run mode of the word composition fill of Strong's entries (roadmap 0034); like <see cref="VocabRoot"/> it has no <see cref="AgentMode"/>
    /// value. <c>BibleBookId</c> holds the lexicon <c>LanguageId</c>, <c>From/ToHebRefId</c> the priority rank range.
    /// </summary>
    public const string Composition = "composition";

    /// <summary>
    /// Run mode of the German translation of Strong's texts (roadmap 0036.2); no <see cref="AgentMode"/> value. <c>BibleBookId</c> is 0, <c>FromRefId</c> 1 and
    /// <c>ToRefId</c> the entry cap; <c>IncludeConfirmed</c> = also ask entries a former run had rejected.
    /// </summary>
    public const string StrongsGerman = "strongs-german";

    /// <summary>
    /// Run mode of the German glosses of the Grammatik forms (roadmap 0037.7); no <see cref="AgentMode"/> value. <c>BibleBookId</c> holds language and part of
    /// speech (<c>FormGlossSelection.Encode</c>), <c>FromRefId</c> 1 and <c>ToRefId</c> the lemma group cap; <c>IncludeConfirmed</c> = also ask codes a former run had rejected.
    /// </summary>
    public const string FormGloss = "form-gloss";

    /// <summary>
    /// Run mode of the AI proposals for empty slots of the Grammatik tables (roadmap 0037.11); no <see cref="AgentMode"/> value. <c>BibleBookId</c> holds language and part
    /// of speech like <see cref="FormGloss"/>, <c>FromRefId</c> 1 and <c>ToRefId</c> the lemma group cap; <c>IncludeConfirmed</c> = also ask slots a maintainer had rejected and slots an earlier run answered null;
    /// the table filter is in <c>LemmaFormFillRuns</c>.
    /// </summary>
    public const string FormFill = "form-fill";

    /// <summary>
    /// Run mode of the AI proposals for speakers (roadmap 0041.8); no <see cref="AgentMode"/> value. <c>BibleBookId</c> is the book of the selection
    /// (0 = whole Bible), <c>From/ToHebRefId</c> the range, <c>IncludeConfirmed</c> = also ask words answered before. No run can be started before 0041.8b.
    /// </summary>
    public const string SpeakerTag = "speaker-tag";

    public static string ToDb(this AgentMode mode) => mode switch
    {
        AgentMode.Redo => Redo,
        AgentMode.Lemma => Lemma,
        AgentMode.LxxTag => LxxTag,
        _ => FillOpen,
    };

    public static bool TryParse(string? text, out AgentMode mode)
    {
        mode = AgentMode.Redo;
        switch (text?.Trim().ToLowerInvariant())
        {
            case null or "" or Redo:
                return true;
            case FillOpen:
                mode = AgentMode.FillOpen;
                return true;
            case Lemma:
                mode = AgentMode.Lemma;
                return true;
            case LxxTag:
                mode = AgentMode.LxxTag;
                return true;
            default:
                return false;
        }
    }
}
