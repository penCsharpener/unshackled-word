namespace UnshackledWord.Application.Features.AgentMapping;

/// <summary>
/// JSON Schema of the answer of 04-work-package.md ("Answer format"). One string for everything: it goes into the static prompt prefix
/// (placeholder <c>{{ANSWER_SCHEMA}}</c> of the prompt files) and into the structured-output parameter of the adapters. Rows are arrays
/// (tuples) to keep the answer short; the exact element rules are checked by <see cref="AgentAnswerParser"/> and the validator, not here.
/// </summary>
public static class AgentAnswerSchema
{
    public const string Placeholder = "{{ANSWER_SCHEMA}}";

    public const string Json = """
        {"type":"object","properties":{"packageId":{"type":"string"},"verses":{"type":"array","items":{"type":"object","properties":{"v":{"type":"string"},"links":{"type":"array","items":{"type":"array","items":{"type":"string"}}},"added":{"type":"array","items":{"type":"array","items":{"type":"string"}}},"lemmas":{"type":"array","items":{"type":"array","items":{"type":"string"}}},"parts":{"type":"array","items":{"type":"array","items":{"anyOf":[{"type":"string"},{"type":"integer"}]}}},"unmapped":{"type":"array","items":{"type":"array","items":{"type":"string"}}},"note":{"type":"string"}},"required":["v","links","added","lemmas","parts","unmapped"]}}},"required":["packageId","verses"]}
        """;

    /// <summary>
    /// Run mode <c>lemma</c> (roadmap 0018, 06-ai-runs.md): a diff against the package, silence keeps. <c>lemmas</c> as in the mapping
    /// answer, <c>roles</c> <c>[german, source, role, morpheme?]</c>, <c>added</c> <c>[german, parentGerman]</c> (a linked subject pronoun
    /// becomes an added word), <c>partLemmas</c> <c>[german, partOrder, partLemma]</c>. No <c>links</c>: links are fixed.
    /// </summary>
    public const string LemmaJson = """
        {"type":"object","properties":{"packageId":{"type":"string"},"verses":{"type":"array","items":{"type":"object","properties":{"v":{"type":"string"},"lemmas":{"type":"array","items":{"type":"array","items":{"type":"string"}}},"roles":{"type":"array","items":{"type":"array","items":{"type":"string"}}},"added":{"type":"array","items":{"type":"array","items":{"type":"string"}}},"partLemmas":{"type":"array","items":{"type":"array","items":{"anyOf":[{"type":"string"},{"type":"integer"}]}}},"note":{"type":"string"}},"required":["v"]}}},"required":["packageId","verses"]}
        """;

    /// <summary>
    /// Run mode <c>vocab-form</c> (roadmap 0022.13): <c>forms</c> rows <c>[entryId, form]</c>; an entry the model cannot form is left out.
    /// </summary>
    public const string VocabFormJson = """
        {"type":"object","properties":{"forms":{"type":"array","items":{"type":"array","items":{"type":"string"}}}},"required":["forms"]}
        """;

    /// <summary>
    /// Run mode <c>vocab-root</c> (roadmap 0030.4): per answered entry <c>id</c>, <c>simple</c>, <c>prefixes</c> (Strong's keys of the stripped prepositions),
    /// <c>rootKey</c> (Greek), <c>rootLetters</c> (Hebrew), <c>confidence</c> and <c>note</c>; an entry the model cannot decide is left out.
    /// </summary>
    public const string VocabRootJson = """
        {"type":"object","properties":{"roots":{"type":"array","items":{"type":"object","properties":{"id":{"type":"string"},"simple":{"type":"boolean"},"prefixes":{"type":"array","items":{"type":"string"}},"rootKey":{"type":"string"},"rootLetters":{"type":"string"},"confidence":{"type":"string","enum":["high","low"]},"note":{"type":"string"}},"required":["id"]}}},"required":["roots"]}
        """;

    /// <summary>
    /// Run mode <c>composition</c> (roadmap 0034.8): per answered entry <c>key</c>, <c>outcome</c>, <c>confidence</c>, <c>parts</c> (<c>kind</c>, <c>key</c> or <c>form</c>,
    /// <c>position</c>, <c>hedged</c>) and a short <c>note</c>; an entry the model cannot decide is answered <c>unknown</c> or left out.
    /// </summary>
    public const string CompositionJson = """
        {"type":"object","properties":{"answers":{"type":"array","items":{"type":"object","properties":{"key":{"type":"string"},"outcome":{"type":"string","enum":["links","primitive","foreign","unknown"]},"confidence":{"type":"string","enum":["high","low"]},"parts":{"type":"array","items":{"type":"object","properties":{"kind":{"type":"string","enum":["prefix","stem","compoundPart","derivedFrom","root","borrowedFrom","variantOf"]},"key":{"type":"string"},"form":{"type":"string"},"position":{"type":"integer"},"hedged":{"type":"boolean"}},"required":["kind","position"]}},"note":{"type":"string"}},"required":["key","outcome","confidence"]}}},"required":["answers"]}
        """;

    /// <summary>
    /// Run mode <c>lxx-tag</c> (roadmap 0028.7, prompts <c>lxx-tag-v1</c>/<c>v2</c>; <c>note</c> before <c>words</c> since v2): per verse <c>words</c> rows
    /// <c>[position, lemma, strongs, morph, heb, confidence]</c> (<c>heb</c> an array of Hebrew positions, <c>confidence</c> <c>high</c>/<c>low</c>),
    /// every LXX word exactly once, and an optional <c>note</c>. The row rules are checked by <see cref="Lxx.LxxAgentAnswerParser"/> and the validator.
    /// </summary>
    public const string LxxJson = """
        {"type":"object","properties":{"packageId":{"type":"string"},"verses":{"type":"array","items":{"type":"object","properties":{"v":{"type":"string"},"note":{"type":"string"},"words":{"type":"array","items":{"type":"array","items":{"anyOf":[{"type":"string"},{"type":"integer"},{"type":"array","items":{"type":"integer"}}]}}}},"required":["v","words"]}}},"required":["packageId","verses"]}
        """;

    /// <summary>Run mode <c>strongs-german</c> (roadmap 0036.2): per text its <c>kind</c> and the <c>german</c> translation.</summary>
    public const string StrongsGermanJson = """
        {"type":"object","properties":{"texts":{"type":"array","items":{"type":"object","properties":{"kind":{"type":"string","enum":["lexicon","derivation","strongsDef"]},"german":{"type":"string"}},"required":["kind","german"]}}},"required":["texts"]}
        """;

    /// <summary>Run mode <c>form-gloss</c> (roadmap 0037.7): per code (and Hebrew suffix) of the package one German <c>gloss</c>.</summary>
    public const string FormGlossJson = """
        {"type":"object","properties":{"glosses":{"type":"array","items":{"type":"object","properties":{"code":{"type":"string"},"suffix":{"type":"string"},"gloss":{"type":"string"}},"required":["code","gloss"]}}},"required":["glosses"]}
        """;

    /// <summary>Run mode <c>form-fill</c> (roadmap 0037.11): per slot (code) the <c>form</c> or null when the word has no such form.</summary>
    public const string FormFillJson = """
        {"type":"object","properties":{"slots":{"type":"array","items":{"type":"object","properties":{"code":{"type":"string"},"form":{"type":["string","null"]}},"required":["code","form"]}}},"required":["slots"]}
        """;

    /// <summary>
    /// Run mode <c>speaker-tag</c> (roadmap 0041.8): per task (<c>id</c>) ranges of word numbers with <c>speaker</c> (key, <c>narrator</c> or
    /// <c>unknown</c>), <c>confidence</c> and a short <c>reason</c>. Checked by <see cref="Speakers.AiRun.SpeakerAnswerValidator"/>.
    /// </summary>
    public const string SpeakerTagJson = """
        {"type":"object","properties":{"tasks":{"type":"array","items":{"type":"object","properties":{"id":{"type":"string"},"ranges":{"type":"array","items":{"type":"object","properties":{"from":{"type":"integer"},"to":{"type":"integer"},"speaker":{"type":"string"},"name":{"type":"string"},"confidence":{"type":"string","enum":["high","low"]},"reason":{"type":"string"}},"required":["from","to","speaker","confidence","reason"]}}},"required":["id","ranges"]}}},"required":["tasks"]}
        """;

    /// <summary>The schema of a run mode.</summary>
    public static string For(AgentMode mode) => mode switch
    {
        AgentMode.Lemma => LemmaJson,
        AgentMode.LxxTag => LxxJson,
        _ => Json,
    };

    /// <summary>The schema of a prompt language (<c>greek</c>, <c>lemma-hebrew</c>, <c>lxx-tag</c>, <c>vocab-form-greek</c> …).</summary>
    public static string ForLanguage(string language) =>
        language.StartsWith(AgentPromptProvider.VocabFormPrefix, StringComparison.Ordinal) ? VocabFormJson
        : language.StartsWith(AgentPromptProvider.VocabRootPrefix, StringComparison.Ordinal) ? VocabRootJson
        : language.StartsWith(AgentPromptProvider.CompositionPrefix, StringComparison.Ordinal) ? CompositionJson
        : language.StartsWith(AgentPromptProvider.LemmaPrefix, StringComparison.Ordinal) ? LemmaJson
        : language == AgentPromptProvider.LxxTagLanguage ? LxxJson
        : language == AgentPromptProvider.StrongsGermanLanguage ? StrongsGermanJson
        : language == AgentPromptProvider.FormGlossLanguage ? FormGlossJson
        : language == AgentPromptProvider.FormFillLanguage ? FormFillJson
        : language == AgentPromptProvider.SpeakerTagLanguage ? SpeakerTagJson
        : Json;
}
