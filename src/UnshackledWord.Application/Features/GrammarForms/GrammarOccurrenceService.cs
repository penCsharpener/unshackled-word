using System.Text;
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

/// <summary>Verse hits of one form of the Grammatik page (roadmap 0037.4): the NT occurrences reader narrowed to Strong's variants of the group, one code and one form key.</summary>
public interface IGrammarOccurrenceService
{
    Task<GrammarOccurrenceOutcome> GetAsync(string lemmaKey, string code, string formKey, string? corpus, string? status, int page, CancellationToken token = default);
}

public sealed class GrammarOccurrenceService : IGrammarOccurrenceService
{
    public const int PageSize = 30;

    private readonly ILemmaFormsReadRepository _forms;
    private readonly IStrongsStatsRepository _stats;

    public GrammarOccurrenceService(ILemmaFormsReadRepository forms, IStrongsStatsRepository stats)
    {
        _forms = forms;
        _stats = stats;
    }

    public async Task<GrammarOccurrenceOutcome> GetAsync(string lemmaKey, string code, string formKey, string? corpus, string? status, int page, CancellationToken token = default)
    {
        if (!string.IsNullOrWhiteSpace(corpus) && corpus != "nt") return new() { Error = "corpus" };
        if (!string.IsNullOrWhiteSpace(status) && status is not ("confirmed" or "proposed")) return new() { Error = "status" };
        if (string.IsNullOrWhiteSpace(code)) return new() { Error = "code" };
        if (string.IsNullOrWhiteSpace(formKey)) return new() { Error = "formKey" };
        if (page < 1) return new() { Error = "page" };

        var group = await _forms.FindGroupAsync(lemmaKey.Normalize(NormalizationForm.FormC).Trim(), token);
        if (group is null) return new() { NotFound = true };
        if (group.Language != LemmaLanguage.Greek) return new() { Error = "corpus" };

        var key = formKey.Normalize(NormalizationForm.FormC).Trim();
        IReadOnlyList<string> surfaces = [];

        // NT words are all confirmed; a proposed list stays empty until the LXX corpus (0037.6).
        if (status != "proposed")
        {
            var all = await _forms.GetGreekSurfacesAsync(group.Variants, code.Trim(), token);
            surfaces = [.. all.Where(s => FormKeyNormalizer.Key(s, LemmaLanguage.Greek) == key)];
        }

        var filter = new StrongsOccurrenceFilter(Codes: [code.Trim()], Surfaces: surfaces);
        var total = surfaces.Count == 0 ? 0 : await _stats.CountOccurrencesAsync(group.Variants, false, filter, token);
        var rows = total == 0 || (long)(page - 1) * PageSize >= total
            ? []
            : await _stats.GetOccurrencesAsync(group.Variants, false, filter, (page - 1) * PageSize, PageSize, token);

        return new()
        {
            Response = new GetStrongsOccurrencesResponse
            {
                Strongs = group.BaseStrongs,
                Language = "greek",
                Corpus = "nt",
                Page = page,
                PageSize = PageSize,
                TotalItems = total,
                TotalPages = (int)Math.Ceiling((double)total / PageSize),
                Items = [.. rows.Select(StrongsOccurrenceService.ToResponse)],
            },
        };
    }
}
