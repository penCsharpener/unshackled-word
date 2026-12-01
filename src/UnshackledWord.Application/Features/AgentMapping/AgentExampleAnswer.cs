using UnshackledWord.Domain.WebApi.Elberfelder.GetVerseMapping;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.AgentMapping;

/// <summary>The answer of one verse of a worked example (links against the package hints, "silence keeps a hint") and the Markdown block around package and answer.</summary>
public static class AgentExampleAnswer
{
    private const string Todo = "TODO: reason";
    private const string MappingRoleHead = "head";

    /// <summary>The package id of an example: <c>p_example</c>, or <c>p_example3</c> for example number 3.</summary>
    public static string PackageId(int? number) => "p_example" + number;

    /// <summary>A stored mapping row as the link the answer logic reads.</summary>
    public static VerseMappingLink ToLink(AgentMappingRow row) => new()
    {
        ElbWordId = row.ElbWordId,
        StepWordId = row.StepWordId,
        IsAddedWord = row.IsAddedWord,
        ParentElbWordId = row.ParentElbWordId,
        PartOrder = row.PartOrder,
        GermanWordPart = row.GermanWordPart,
        Role = row.Role,
        StrongsNumber = row.StrongsNumber,
        PartLemma = row.PartLemma,
    };

    public static string Markdown(int? number, string reference, bool confirmed, string packageJson, string answerJson)
    {
        var tag = confirmed ? string.Empty : " [UNCONFIRMED]";
        var numbered = number is null ? string.Empty : $" {number}";

        return $"## Example{numbered}: {reference}{tag}\n\nPackage:\n\n```json\n{packageJson}\n```\n\nAnswer:\n\n```json\n{answerJson}\n```\n\nWhat to notice: \n";
    }

    /// <summary>
    /// The comparison key of one link. Without roles (prompt v1) and for added words the package carries neither role nor morpheme,
    /// so both are normalised to <c>head</c> / null; otherwise a <c>unit</c> row would never match its v1 hint and break the silence.
    /// </summary>
    public static (string? S, string? Parent, int? Order, string? Part, string Role, string? Strongs) Key(
        string? s, string? parent, int? order, string? part, string? role, string? strongs, bool roles) =>
        roles && s is not null ? (s, parent, order, part, role ?? MappingRoleHead, strongs) : (s, parent, order, part, MappingRoleHead, null);

    public static Dictionary<string, object?> Build(AgentVerseMap verse, bool roles, IReadOnlyList<VerseMappingLink> links, IReadOnlyList<AgentLemmaChange> lemmas, string? note, List<string> warnings)
    {
        var localOfGerman = verse.German.ToDictionary(g => g.Value.Id, g => g.Key);
        var localOfSource = verse.Source.ToDictionary(s => s.Value.Id, s => s.Key);

        var answerLinks = new List<object?[]>();
        var answerAdded = new List<object?[]>();
        var answerLemmas = new List<object?[]>();
        var answerParts = new List<object?[]>();
        var answerUnmapped = new List<object?[]>();

        foreach (var (g, token) in verse.German)
        {
            if (token.Status == AgentTokenStatus.Fixed)
            {
                continue;
            }

            var proposed = links.Where(l => l.ElbWordId == token.Id).ToList();
            var proposedKeys = new List<(string? S, string? Parent, int? Order, string? Part, string Role, string? Strongs)>();
            foreach (var l in proposed)
            {
                string? s = null;
                string? parent = null;
                if (l.IsAddedWord)
                {
                    if (l.ParentElbWordId is not { } p || !localOfGerman.TryGetValue(p, out parent))
                    {
                        warnings.Add($"{g}: added word with a parent that is not in this verse; skipped.");
                        continue;
                    }
                }
                else if (l.StepWordId is not { } sid || !localOfSource.TryGetValue(sid, out s))
                {
                    warnings.Add($"{g}: link to an original word that is not in this verse; skipped.");
                    continue;
                }

                proposedKeys.Add(Key(s, parent, l.PartOrder, l.GermanWordPart, l.Role, l.StrongsNumber, roles));
                AddRow(l, s, parent);
            }

            var hintKeys = verse.Hints.Where(h => h.G == g).Select(h => Key(h.S, h.Parent, h.PartOrder, h.Part, h.Role, h.Strongs, roles)).ToList();
            if (proposedKeys.Count == 0 && proposed.Count == 0)
            {
                // Every open word must appear in links, added or unmapped (prompt rule); a hinted word without a link drops its hint.
                answerUnmapped.Add([g, Todo]);
                warnings.Add($"{g}: no link; the unmapped reason is a TODO.");
            }
            else if (SameSet(proposedKeys, hintKeys))
            {
                // Silence keeps the hints: drop the rows this token just added.
                RemoveRowsOf(g);
            }

            continue;

            void AddRow(VerseMappingLink l, string? s, string? parent)
            {
                if (l.IsAddedWord)
                {
                    answerAdded.Add([g, parent]);
                }
                else if (l.PartOrder is { } order)
                {
                    answerParts.Add(roles && l.PartLemma is not null ? [g, s, order, l.GermanWordPart, l.PartLemma] : [g, s, order, l.GermanWordPart]);
                }
                else if (roles && (l.StrongsNumber is not null || (l.Role ?? MappingRoleHead) != MappingRoleHead))
                {
                    answerLinks.Add(l.StrongsNumber is null ? [g, s, l.Role] : [g, s, l.Role ?? MappingRoleHead, l.StrongsNumber]);
                }
                else
                {
                    answerLinks.Add([g, s]);
                }
            }

            void RemoveRowsOf(string id)
            {
                answerLinks.RemoveAll(r => (string?)r[0] == id);
                answerAdded.RemoveAll(r => (string?)r[0] == id);
                answerParts.RemoveAll(r => (string?)r[0] == id);
            }
        }

        foreach (var change in lemmas)
        {
            if (!localOfGerman.TryGetValue(change.ElbWordId, out var g) || verse.German[g] is not { } token)
            {
                warnings.Add($"Lemma change of word {change.ElbWordId} is not in this verse; skipped.");
                continue;
            }

            var sttsChanged = change.Stts is not null && change.Stts != token.Stts;
            if (string.Equals(change.Lemma, token.Lemma, StringComparison.Ordinal) && !sttsChanged)
            {
                continue;
            }

            var upos = sttsChanged && change.PartOfSpeech is not null && change.PartOfSpeech != token.Pos ? change.PartOfSpeech : null;
            answerLemmas.Add(upos is not null ? [g, change.Lemma, change.Stts, upos] : sttsChanged ? [g, change.Lemma, change.Stts] : [g, change.Lemma]);
        }

        var result = new Dictionary<string, object?>
        {
            ["v"] = "v1",
            ["links"] = answerLinks,
            ["added"] = answerAdded,
            ["lemmas"] = answerLemmas,
            ["parts"] = answerParts,
            ["unmapped"] = answerUnmapped,
        };
        if (!string.IsNullOrWhiteSpace(note))
        {
            result["note"] = note;
        }

        return result;
    }

    private static bool SameSet<T>(List<T> a, List<T> b) => a.Count == b.Count && a.All(x => b.Contains(x));
}
