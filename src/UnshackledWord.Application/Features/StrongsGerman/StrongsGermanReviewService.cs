using System.Text.RegularExpressions;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.StrongsGerman;

public enum StrongsGermanReviewOutcome
{
    Ok,

    /// <summary>Approve: there is no proposal for the key and kind (409).</summary>
    NoProposal,

    /// <summary>Key or kind or text is not valid (400).</summary>
    Invalid,
}

public sealed record StrongsGermanReviewResult(StrongsGermanReviewOutcome Outcome, string? Error, StrongsGermanStateResponse? State);

/// <summary>Approve, edit and reject of German Strong's texts per key and kind (roadmap 0036.2); each returns the new state of the key and kind.</summary>
public sealed partial class StrongsGermanReviewService
{
    [GeneratedRegex(@"<[A-Za-z/!][^>]*>")]
    private static partial Regex TagRegex();

    private readonly IStrongsGermanTextRepository _texts;
    private readonly IStrongsLexiconRepository _lexicon;

    public StrongsGermanReviewService(IStrongsGermanTextRepository texts, IStrongsLexiconRepository lexicon)
    {
        _texts = texts;
        _lexicon = lexicon;
    }

    public static string? CheckKey(string? key, string? kind) =>
        !StrongsGermanText.IsKind(kind) ? "kind must be lexicon, derivation, strongsDef or kjvDef."
        : !StrongsGermanText.IsValidKey(kind, key) ? (kind == StrongsGermanText.KindLexicon ? "key must be a lexicon key such as H1254A." : "key must be a base number such as H1254.")
        : null;

    /// <summary>The state of one key and kind (never null; empty rows when there is no text).</summary>
    public async Task<StrongsGermanStateResponse> GetStateAsync(string key, string kind, CancellationToken token = default) =>
        BuildState(key, kind, await _texts.GetByKeysAsync([key], token), await RawEnglishAsync(key, kind, token));

    public async Task<StrongsGermanReviewResult> ApproveAsync(string key, string kind, int userId, CancellationToken token = default)
    {
        if (CheckKey(key, kind) is { } error)
        {
            return new StrongsGermanReviewResult(StrongsGermanReviewOutcome.Invalid, error, null);
        }

        if (!await _texts.ApproveAsync(key, kind, userId, token))
        {
            return new StrongsGermanReviewResult(StrongsGermanReviewOutcome.NoProposal, $"There is no proposal for {key} {kind}.", null);
        }

        return new StrongsGermanReviewResult(StrongsGermanReviewOutcome.Ok, null, await GetStateAsync(key, kind, token));
    }

    public async Task<StrongsGermanReviewResult> EditAsync(string key, string kind, string? text, int userId, CancellationToken token = default)
    {
        var error = CheckKey(key, kind);
        var clean = StrongsGermanValidator.Clean(text);

        error ??= clean.Length == 0 ? "text must not be empty."
            : clean.Length > StrongsGermanText.MaxTextLength ? $"text must have at most {StrongsGermanText.MaxTextLength} characters."
            : TagRegex().IsMatch(clean) ? "text must be plain text without markup."
            : null;

        if (error is not null)
        {
            return new StrongsGermanReviewResult(StrongsGermanReviewOutcome.Invalid, error, null);
        }

        await _texts.SaveHumanAsync(key, kind, clean, StrongsGermanText.HashSource(await RawEnglishAsync(key, kind, token)), userId, token);

        return new StrongsGermanReviewResult(StrongsGermanReviewOutcome.Ok, null, await GetStateAsync(key, kind, token));
    }

    public async Task<StrongsGermanReviewResult> RejectAsync(string key, string kind, CancellationToken token = default)
    {
        if (CheckKey(key, kind) is { } error)
        {
            return new StrongsGermanReviewResult(StrongsGermanReviewOutcome.Invalid, error, null);
        }

        if (!await _texts.DeleteProposalAsync(key, kind, token))
        {
            return new StrongsGermanReviewResult(StrongsGermanReviewOutcome.NoProposal, $"There is no proposal for {key} {kind}.", null);
        }

        return new StrongsGermanReviewResult(StrongsGermanReviewOutcome.Ok, null, await GetStateAsync(key, kind, token));
    }

    /// <summary>The stored English value of a key and kind (its hash is the <c>SourceHash</c>); null when it is not in this installation.</summary>
    public async Task<string?> RawEnglishAsync(string key, string kind, CancellationToken token = default)
    {
        if (kind == StrongsGermanText.KindLexicon)
        {
            if (StrongsNumber.Parse(key).Value is not { } number)
            {
                return null;
            }

            return (await _lexicon.GetEntriesAsync(number, token))
                .FirstOrDefault(e => StrongsGermanText.LexiconKey(e.LanguageId, e.Number, e.Extra) == key)?.Lexicon;
        }

        var entry = await _texts.GetDictionaryEntryAsync(key, token);

        return kind switch
        {
            StrongsGermanText.KindDerivation => entry?.Derivation,
            StrongsGermanText.KindStrongsDef => entry?.StrongsDef,
            StrongsGermanText.KindKjvDef => entry?.KjvDef,
            _ => null,
        };
    }

    /// <summary>Pure: both rows of the key and kind; <c>Outdated</c> when the hash differs from the hash of <paramref name="rawEnglish"/>.</summary>
    public static StrongsGermanStateResponse BuildState(string key, string kind, IEnumerable<StrongsGermanTextDbo> rows, string? rawEnglish)
    {
        var current = StrongsGermanText.HashSource(rawEnglish);

        StrongsGermanRowResponse? Row(string status) =>
            rows.FirstOrDefault(r => r.Key == key && r.Kind == kind && r.Status == status) is { } r
                ? new StrongsGermanRowResponse
                {
                    Text = r.Text,
                    Status = r.Status,
                    Source = r.Source,
                    Outdated = r.SourceHash is not null && current is not null && r.SourceHash != current,
                    Model = r.Model,
                }
                : null;

        return new StrongsGermanStateResponse { Key = key, Kind = kind, Approved = Row(StrongsGermanText.Approved), Proposed = Row(StrongsGermanText.Proposed) };
    }
}
