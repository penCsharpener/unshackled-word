using System.Text;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Features.StrongsOccurrences;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Elberfelder.GetStrongsOccurrences;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>Result of <see cref="IGrammarOccurrenceService"/>: the page, or why there is none (<see cref="NotFound"/> = unknown lemma key, <see cref="Error"/> = invalid parameter).</summary>
public sealed class GrammarOccurrenceOutcome
{
    public GetStrongsOccurrencesResponse? Response { get; init; }
    public bool NotFound { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// Verse hits of one form of the Grammatik page (roadmap 0037.4, 0037.5): the NT (Greek) or OT (Hebrew/Aramaic) occurrences reader narrowed to the Strong's variants of
/// the group, one code and one form key (and, for Hebrew, the pronominal suffix).
/// </summary>
public interface IGrammarOccurrenceService
{
    Task<GrammarOccurrenceOutcome> GetAsync(string lemmaKey, string code, string formKey, string? corpus, string? status, int page, CancellationToken token = default);

    Task<GrammarOccurrenceOutcome> GetAsync(string lemmaKey, string code, string formKey, string? corpus, string? status, int page, string? suffix, CancellationToken token = default);
}

public sealed class GrammarOccurrenceService : IGrammarOccurrenceService
{
    public const int PageSize = 30;

    private readonly ILemmaFormsReadRepository _forms;
    private readonly IStrongsStatsRepository _stats;
    private readonly ILxxStrongsOccurrenceRepository _lxx;

    public GrammarOccurrenceService(ILemmaFormsReadRepository forms, IStrongsStatsRepository stats, ILxxStrongsOccurrenceRepository lxx)
    {
        _forms = forms;
        _stats = stats;
        _lxx = lxx;
    }

    public Task<GrammarOccurrenceOutcome> GetAsync(string lemmaKey, string code, string formKey, string? corpus, string? status, int page, CancellationToken token = default)
        => GetAsync(lemmaKey, code, formKey, corpus, status, page, null, token);

    public async Task<GrammarOccurrenceOutcome> GetAsync(string lemmaKey, string code, string formKey, string? corpus, string? status, int page, string? suffix, CancellationToken token = default)
    {
        if (!string.IsNullOrWhiteSpace(corpus) && corpus is not ("nt" or "ot" or "lxx")) return new() { Error = "corpus" };
        if (!string.IsNullOrWhiteSpace(status) && status is not ("confirmed" or "proposed")) return new() { Error = "status" };
        if (string.IsNullOrWhiteSpace(code)) return new() { Error = "code" };
        if (string.IsNullOrWhiteSpace(formKey)) return new() { Error = "formKey" };
        if (page < 1) return new() { Error = "page" };

        var group = await _forms.FindGroupAsync(lemmaKey.Normalize(NormalizationForm.FormC).Trim(), token);
        if (group is null) return new() { NotFound = true };
        var hebrew = group.Language != LemmaLanguage.Greek;
        if (!string.IsNullOrWhiteSpace(corpus) && corpus != (hebrew ? "ot" : "nt") && !(corpus == "lxx" && !hebrew)) return new() { Error = "corpus" };

        var key = formKey.Normalize(NormalizationForm.FormC).Trim();
        var trimmedCode = code.Trim();
        if (corpus == "lxx")
        {
            return await GetLxxAsync(group, trimmedCode, key, status, page, token);
        }

        IReadOnlyList<string> codes = [trimmedCode];
        IReadOnlyList<string> surfaces = [];

        // NT and OT words are all confirmed; a proposed list stays empty until the LXX corpus (0037.6).
        if (status != "proposed")
        {
            if (hebrew)
            {
                (codes, surfaces) = await HebrewMatchesAsync(group.Variants, trimmedCode, string.IsNullOrWhiteSpace(suffix) ? null : suffix.Trim(), key, token);
            }
            else
            {
                var all = await _forms.GetGreekSurfacesAsync(group.Variants, trimmedCode, token);
                surfaces = [.. all.Where(s => FormKeyNormalizer.Key(s, LemmaLanguage.Greek) == key)];
            }
        }

        var filter = new StrongsOccurrenceFilter(Codes: codes, Surfaces: surfaces);
        var total = surfaces.Count == 0 ? 0 : await _stats.CountOccurrencesAsync(group.Variants, hebrew, filter, token);
        var rows = total == 0 || (long)(page - 1) * PageSize >= total
            ? []
            : await _stats.GetOccurrencesAsync(group.Variants, hebrew, filter, (page - 1) * PageSize, PageSize, token);

        return new()
        {
            Response = new GetStrongsOccurrencesResponse
            {
                Strongs = group.BaseStrongs,
                Language = hebrew ? "hebrew" : "greek",
                Corpus = hebrew ? "ot" : "nt",
                Page = page,
                PageSize = PageSize,
                TotalItems = total,
                TotalPages = (int)Math.Ceiling((double)total / PageSize),
                Items = [.. rows.Select(StrongsOccurrenceService.ToResponse)],
            },
        };
    }

    /// <summary>
    /// LXX hits of one Greek form (roadmap 0037.6): the tags of the group's Strong's variants with this code whose word spelling has this form key, confirmed
    /// ones first. <paramref name="status"/> narrows to confirmed or proposed; each item names its tag status.
    /// </summary>
    private async Task<GrammarOccurrenceOutcome> GetLxxAsync(LemmaGroupInfo group, string code, string key, string? status, int page, CancellationToken token)
    {
        var filterStatus = string.IsNullOrWhiteSpace(status) ? null : status;
        var surfaces = (await _forms.GetLxxSurfacesAsync(group.Variants, code, filterStatus, token))
            .Where(s => FormKeyNormalizer.Key(s, LemmaLanguage.Greek) == key)
            .ToList();
        var total = surfaces.Count == 0 ? 0 : await _lxx.CountFormAsync(group.Variants, code, surfaces, filterStatus, token);
        var rows = total == 0 || (long)(page - 1) * PageSize >= total
            ? []
            : await _lxx.GetFormPageAsync(group.Variants, code, surfaces, filterStatus, (page - 1) * PageSize, PageSize, token);

        return new()
        {
            Response = new GetStrongsOccurrencesResponse
            {
                Strongs = group.BaseStrongs,
                Language = "greek",
                Corpus = "lxx",
                Page = page,
                PageSize = PageSize,
                TotalItems = total,
                TotalPages = (int)Math.Ceiling((double)total / PageSize),
                LxxItems = [.. rows.Select(StrongsOccurrenceService.ToLxxResponse)],
            },
        };
    }

    /// <summary>
    /// The full grammar strings (<c>Hc/Vqw3ms</c>) and segmented texts (<c>וַ/יָּ֣קָם</c>) of the words whose root segment has this code, suffix and form key; the reader matches on
    /// them, so prefixed spellings of the form are found too.
    /// </summary>
    private async Task<(IReadOnlyList<string> Codes, IReadOnlyList<string> Surfaces)> HebrewMatchesAsync(
        IReadOnlyList<string> variants, string code, string? suffix, string formKey, CancellationToken token)
    {
        var pairs = await _forms.GetHebrewSurfacesAsync(variants, token);
        var matching = pairs
            .Where(p =>
            {
                var root = HebrewFormsBuilder.SplitRoot(p.Grammar, p.HebrewNormalised, out _);
                return root is not null && root.Code == code && root.Suffix == suffix && root.FormKey == formKey;
            })
            .ToList();

        return ([.. matching.Select(p => p.Grammar).Distinct()], [.. matching.Select(p => p.HebrewNormalised).Distinct()]);
    }
}
