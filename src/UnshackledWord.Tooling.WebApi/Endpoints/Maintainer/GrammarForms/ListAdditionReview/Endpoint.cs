using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.FormFill;
using UnshackledWord.Application.Features.GrammarForms.Layout;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.ListAdditionReview;

/// <summary>Maintainer: the review list of added forms (roadmap 0037.10), proposals of form-fill runs first of all.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListGrammarFormAdditionReviewRequest, GrammarFormAdditionReviewListResponse>
{
    private const int PageSize = 50;

    private readonly GrammarFormAdditionRepository _repository;
    private readonly ILemmaFormsReadRepository _groups;

    public Endpoint(GrammarFormAdditionRepository repository, ILemmaFormsReadRepository groups)
    {
        _repository = repository;
        _groups = groups;
    }

    public override void Configure()
    {
        Get("grammar-forms/additions/review");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Page (50 rows) of the added forms: `lemma` (part of the lemma key), `status` (`proposed` default, `confirmed`, `rejected`, `all`), `page`, `tableFilter` (table id or prefix ending in `.*`; status counts ignore it). Rows carry the addition (with status and origin), lemma, decoded German label and `attested` (occurrences of attested rows of the same form; an attested proposal can only be rejected); `table` (paradigm table of the code) and `neighbours` (attested forms of that table); the response also counts every status for the lemma filter. 400 for an unknown status or table filter.");
    }

    public override async Task HandleAsync(ListGrammarFormAdditionReviewRequest req, CancellationToken ct)
    {
        var status = string.IsNullOrWhiteSpace(req.Status) ? GrammarFormAdditionStatus.Proposed : req.Status.Trim().ToLowerInvariant();

        if (status != "all" && status is not (GrammarFormAdditionStatus.Proposed or GrammarFormAdditionStatus.Confirmed or GrammarFormAdditionStatus.Rejected))
        {
            AddError(r => r.Status!, "Unknown status.");
            await Send.ErrorsAsync(StatusCodes.Status400BadRequest, ct);

            return;
        }

        if (!FormFillTableFilter.TryParse(req.TableFilter, out var filter, out var error))
        {
            AddError(r => r.TableFilter!, error!);
            await Send.ErrorsAsync(StatusCodes.Status400BadRequest, ct);

            return;
        }

        var page = Math.Max(req.Page ?? 1, 1);
        var list = await _repository.ListReviewAsync(req.Lemma, status == "all" ? null : status, page, ct, filter is not null);
        await EnrichAsync(list.Rows, _groups, ct);
        ApplyTableFilter(list, filter, page);

        await Send.OkAsync(list, ct);
    }

    /// <summary>With a table filter the list arrives unpaged: keeps the rows of the matching tables (rows without a table never match) and pages them.</summary>
    internal static void ApplyTableFilter(GrammarFormAdditionReviewListResponse list, FormFillTableFilter? filter, int page)
    {
        if (filter is null)
        {
            return;
        }

        var matching = list.Rows.Where(r => r.Table.Length > 0 && filter.Matches(r.Table)).ToList();
        list.Total = matching.Count;
        list.Rows = [.. matching.Skip((page - 1) * PageSize).Take(PageSize)];
    }

    /// <summary>Fills table and neighbours of the rows, one layout per lemma group.</summary>
    internal static async Task EnrichAsync(List<GrammarFormAdditionReviewRow> rows, ILemmaFormsReadRepository groups, CancellationToken ct)
    {
        var cache = new Dictionary<string, Dictionary<string, (string TableId, List<AdditionNeighbour> Neighbours)>?>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            var key = row.Addition.LemmaKey;

            if (!cache.TryGetValue(key, out var context))
            {
                var group = await groups.FindGroupAsync(key, ct);
                context = group is null
                    ? null
                    : AdditionTableContext.Build(ParadigmLayoutBuilder.Build(await groups.GetFormsAsync(group.Id, ct), group.PartOfSpeech), group.Language, group.PartOfSpeech);
                cache[key] = context;
            }

            if (context is not null && string.IsNullOrEmpty(row.Addition.Suffix) && context.TryGetValue(row.Addition.Code, out var entry))
            {
                row.Table = entry.TableId;
                row.Neighbours = [.. entry.Neighbours.Select(n => new GrammarFormAdditionNeighbour { Code = n.Code, Label = n.Label, Form = n.Form })];
            }
        }
    }
}
