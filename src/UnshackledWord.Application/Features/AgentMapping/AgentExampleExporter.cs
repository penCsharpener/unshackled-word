using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.WebApi.Elberfelder.GetVerseMapping;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.AgentMapping;

public enum AgentExampleOutcome
{
    Ok,
    BadRequest,
    NotFound,
    Conflict,
}

public sealed class AgentExampleResult
{
    public AgentExampleOutcome Outcome { get; init; }
    public string? Error { get; init; }
    public AgentExampleResponse? Example { get; init; }
}

/// <summary>Turns a stored proposal into the package and answer JSON of a worked example for the agent prompt files.</summary>
public interface IAgentExampleExporter
{
    Task<AgentExampleResult> ExportAsync(GetAgentExampleRequest request, int userId, CancellationToken token = default);

    /// <summary>The same worked example from the live (human-confirmed) mapping of one verse; dry run, nothing is stored.</summary>
    Task<AgentExampleResult> ExportVerseAsync(GetAgentVerseExampleRequest request, int userId, CancellationToken token = default);
}

/// <summary>
/// Builds a one-verse package of the proposal's verse (dry run, so nothing is stored) and writes the proposal as an answer against its hints:
/// a German word whose proposed links equal the hints is left out ("silence keeps a hint"). The package reflects the live data, so the proposal
/// should still be unmerged; after a merge the links are fixed and the example would be empty.
/// </summary>
public sealed class AgentExampleExporter : IAgentExampleExporter
{
    private static readonly Regex VersionPattern = new("^(greek|hebrew)-v[1-9][0-9]*$", RegexOptions.Compiled);

    private static readonly JsonSerializerOptions Compact = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly IAgentReviewRepository _proposals;
    private readonly IAgentPackageBuilder _builder;
    private readonly IAgentDataRepository _data;

    public AgentExampleExporter(IAgentReviewRepository proposals, IAgentPackageBuilder builder, IAgentDataRepository data)
    {
        _proposals = proposals;
        _builder = builder;
        _data = data;
    }

    public async Task<AgentExampleResult> ExportAsync(GetAgentExampleRequest request, int userId, CancellationToken token = default)
    {
        if (!AgentModes.TryParse(request.Mode, out var mode) || mode == AgentMode.Lemma)
        {
            return Fail(AgentExampleOutcome.BadRequest, "mode must be redo or fill-open; lemma mode examples are not supported yet.");
        }

        if (request.Number is < 1 or > 99)
        {
            return Fail(AgentExampleOutcome.BadRequest, "number must be between 1 and 99.");
        }

        var record = await _proposals.GetAsync(request.Id, token);
        if (record is null)
        {
            return Fail(AgentExampleOutcome.NotFound, $"Proposal {request.Id} does not exist.");
        }

        if (record.RolesJson is not null)
        {
            return Fail(AgentExampleOutcome.BadRequest, "Lemma-mode proposals are not supported yet.");
        }

        var promptVersion = string.IsNullOrWhiteSpace(request.PromptVersion) ? $"{record.Language}-v2" : request.PromptVersion.Trim();
        var maps = new List<AgentPackageMap>();
        var built = await _builder.BuildAsync(new AgentBuildRequest
        {
            Range = new AgentRange { BibleBookId = record.BibleBookId, FromChapter = record.Chapter, FromVerse = record.Verse, ToChapter = record.Chapter, ToVerse = record.Verse },
            Mode = mode,
            UserId = userId,
            DryRun = true,
            PromptVersion = promptVersion,
            Maps = maps,
        }, token);

        if (built is null || built.Packages.Count == 0 || maps.Count == 0)
        {
            return Fail(AgentExampleOutcome.Conflict, "The verse has no open work any more (every word is fixed), so no example package can be built. Export the example before the proposal is merged.");
        }

        var package = built.Packages[0].Package;
        var map = maps[0];
        var packageId = AgentExampleAnswer.PackageId(request.Number);
        package.PackageId = packageId;

        var warnings = new List<string>();
        if (record.Status != AgentProposalStatuses.Open)
        {
            warnings.Add($"The proposal is {record.Status}; if it was merged, its links are fixed in the live data and the package no longer shows the hints the model saw.");
        }

        var verse = map.Verses["v1"];
        var links = JsonSerializer.Deserialize<List<VerseMappingLink>>(record.LinksJson, AgentPackageMap.Json) ?? [];
        var lemmas = string.IsNullOrEmpty(record.LemmasJson) ? [] : JsonSerializer.Deserialize<List<AgentLemmaChange>>(record.LemmasJson, AgentPackageMap.Json) ?? [];
        var answerVerse = AgentExampleAnswer.Build(verse, map.Roles, links, lemmas, record.Note, warnings);
        var answer = new { packageId, verses = new[] { answerVerse } };

        var packageJson = JsonSerializer.Serialize(package, Compact);
        var answerJson = JsonSerializer.Serialize(answer, Compact);
        var heading = verse.Ref;
        var markdown = AgentExampleAnswer.Markdown(request.Number, heading, request.Confirmed, packageJson, answerJson);

        return new AgentExampleResult
        {
            Outcome = AgentExampleOutcome.Ok,
            Example = new AgentExampleResponse
            {
                ProposalId = record.Id,
                ProposalStatus = record.Status,
                Mode = mode.ToDb(),
                Ref = heading,
                PromptVersion = promptVersion,
                PackageJson = packageJson,
                AnswerJson = answerJson,
                Markdown = markdown,
                Warnings = warnings,
            },
        };
    }

    public async Task<AgentExampleResult> ExportVerseAsync(GetAgentVerseExampleRequest request, int userId, CancellationToken token = default)
    {
        if (!AgentModes.TryParse(request.Mode, out var mode))
        {
            return Fail(AgentExampleOutcome.BadRequest, "mode must be redo or fill-open.");
        }

        if (mode is AgentMode.Lemma or AgentMode.LxxTag)
        {
            return Fail(AgentExampleOutcome.BadRequest, $"Examples of mode {mode.ToDb()} are not supported yet; use redo or fill-open.");
        }

        if (request.Number is < 1 or > 99)
        {
            return Fail(AgentExampleOutcome.BadRequest, "number must be between 1 and 99.");
        }

        var parsed = BibleReferenceParser.Parse(request.Ref);
        if (parsed.Range is not { } range)
        {
            return Fail(AgentExampleOutcome.BadRequest, parsed.Error ?? "Could not read the reference.");
        }

        if (range.StartRefId != range.EndRefId)
        {
            return Fail(AgentExampleOutcome.BadRequest, "Enter exactly one verse, e.g. 'Mk 1:6'.");
        }

        var hebrew = range.BookId <= 39;
        var language = hebrew ? "hebrew" : "greek";
        var promptVersion = string.IsNullOrWhiteSpace(request.PromptVersion) ? $"{language}-v2" : request.PromptVersion.Trim();
        if (!VersionPattern.IsMatch(promptVersion))
        {
            return Fail(AgentExampleOutcome.BadRequest, "promptVersion must look like greek-v2 or hebrew-v1.");
        }

        if (!promptVersion.StartsWith(language + "-", StringComparison.Ordinal))
        {
            return Fail(AgentExampleOutcome.BadRequest, $"{request.Ref.Trim()} is a {language} verse; promptVersion {promptVersion} is for the other language.");
        }

        var chapter = range.StartRefId / 1000 % 1000;
        var verseNumber = range.StartRefId % 1000;
        var data = await _data.GetRangeAsync(range.BookId, chapter, verseNumber, chapter, verseNumber, token);
        if (data.GermanWords.Count == 0)
        {
            return Fail(AgentExampleOutcome.NotFound, $"No Elberfelder text for {request.Ref.Trim()}.");
        }

        if (!data.Mappings.Any(m => m.IsConfirmed))
        {
            return Fail(AgentExampleOutcome.Conflict, $"{request.Ref.Trim()} has no confirmed mapping yet; confirm it in the reader first.");
        }

        var maps = new List<AgentPackageMap>();
        var built = await _builder.BuildAsync(new AgentBuildRequest
        {
            Range = new AgentRange { BibleBookId = range.BookId, FromChapter = chapter, FromVerse = verseNumber, ToChapter = chapter, ToVerse = verseNumber },
            Mode = mode,
            UserId = userId,
            DryRun = true,
            IgnoreConfirmedLinks = true,
            PromptVersion = promptVersion,
            Maps = maps,
        }, token);

        if (built is null || built.Packages.Count == 0 || maps.Count == 0)
        {
            return Fail(AgentExampleOutcome.Conflict, "The verse has no open work any more (every word is fixed), so no example package can be built. Export the example before the proposal is merged.");
        }

        var package = built.Packages[0].Package;
        var map = maps[0];
        var packageId = AgentExampleAnswer.PackageId(request.Number);
        package.PackageId = packageId;

        var verse = map.Verses["v1"];
        var warnings = new List<string>();
        var links = data.Mappings.Select(AgentExampleAnswer.ToLink).ToList();
        var answerVerse = AgentExampleAnswer.Build(verse, map.Roles, links, [], null, warnings);
        AddVerseWarnings(verse, map.Roles, data, links, warnings);

        var answer = new { packageId, verses = new[] { answerVerse } };
        var packageJson = JsonSerializer.Serialize(package, Compact);
        var answerJson = JsonSerializer.Serialize(answer, Compact);

        return new AgentExampleResult
        {
            Outcome = AgentExampleOutcome.Ok,
            Example = new AgentExampleResponse
            {
                Mode = mode.ToDb(),
                Ref = verse.Ref,
                PromptVersion = promptVersion,
                PackageJson = packageJson,
                AnswerJson = answerJson,
                Markdown = AgentExampleAnswer.Markdown(request.Number, verse.Ref, request.Confirmed, packageJson, answerJson),
                Warnings = warnings,
            },
        };
    }

    /// <summary>Things the example cannot express: a word fixed in the package whose live links differ, words with only unconfirmed links, human-edited lemmas.</summary>
    private static void AddVerseWarnings(AgentVerseMap verse, bool roles, AgentRangeData data, List<VerseMappingLink> links, List<string> warnings)
    {
        var localOfGerman = verse.German.ToDictionary(g => g.Value.Id, g => g.Key);
        var localOfSource = verse.Source.ToDictionary(s => s.Value.Id, s => s.Key);
        var confirmedWords = data.Mappings.Where(m => m.IsConfirmed).Select(m => m.ElbWordId).ToHashSet();
        var linkedWords = links.Select(l => l.ElbWordId).ToHashSet();

        var unconfirmed = 0;
        foreach (var (g, token) in verse.German)
        {
            if (linkedWords.Contains(token.Id) && !confirmedWords.Contains(token.Id))
            {
                unconfirmed++;
            }

            if (token.LemmaState == AgentLemmaState.Fixed)
            {
                warnings.Add($"{g}: the lemma was edited by a human and appears as fixed-lemma in the package; the correction is not in the answer.");
            }

            if (token.Status != AgentTokenStatus.Fixed)
            {
                continue;
            }

            var live = links
                .Where(l => l.ElbWordId == token.Id)
                .Select(l => AgentExampleAnswer.Key(
                    l.IsAddedWord ? null : l.StepWordId is { } sid && localOfSource.TryGetValue(sid, out var s) ? s : "?",
                    l.IsAddedWord && l.ParentElbWordId is { } p && localOfGerman.TryGetValue(p, out var parent) ? parent : null,
                    l.PartOrder, l.GermanWordPart, l.Role, l.StrongsNumber, roles))
                .ToList();
            var fixedKeys = verse.Fixed
                .Where(f => f.G == g)
                .Select(f => AgentExampleAnswer.Key(f.S, f.Parent, f.PartOrder, f.Part, f.Role, f.Strongs, roles))
                .ToList();
            if (live.Count != fixedKeys.Count || !live.All(fixedKeys.Contains))
            {
                warnings.Add($"{g} is fixed in the package, its confirmed links differ; fill-open cannot express this, use redo.");
            }
        }

        if (unconfirmed > 0)
        {
            warnings.Add($"{unconfirmed} words have unconfirmed links; the answer is silent about them.");
        }
    }

    private static AgentExampleResult Fail(AgentExampleOutcome outcome, string error) => new() { Outcome = outcome, Error = error };
}
