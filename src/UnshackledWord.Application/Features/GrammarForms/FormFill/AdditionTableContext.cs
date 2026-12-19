using UnshackledWord.Application.Features.GrammarForms.Layout;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms.FormFill;

/// <summary>An attested form of a paradigm table with its decoded German label (roadmap 0037.11f).</summary>
public sealed record AdditionNeighbour(string Code, string Label, string Form);

/// <summary>Which paradigm table a code of a lemma group belongs to and the attested forms of that table, for the review of proposed additions (roadmap 0037.11f, pure).</summary>
public static class AdditionTableContext
{
    /// <summary>Per code of a layout cell (also empty ones): its table id and the attested forms of the table, one per cell, most attested form of the cell.</summary>
    public static Dictionary<string, (string TableId, List<AdditionNeighbour> Neighbours)> Build(IReadOnlyList<ParadigmSection> sections, string language, string partOfSpeech)
    {
        var hebrew = language is LemmaLanguage.Hebrew or LemmaLanguage.Aramaic;
        var result = new Dictionary<string, (string, List<AdditionNeighbour>)>(StringComparer.Ordinal);

        foreach (var table in sections.SelectMany(s => s.Tables))
        {
            var neighbours = new List<AdditionNeighbour>();
            var codes = new List<string>();

            foreach (var row in table.Rows)
            {
                foreach (var cell in row.Cells)
                {
                    if (FormFillSlotCode.CellCode(table.Id, row.RowKey, cell.ColumnKey, hebrew) is { } code)
                    {
                        codes.Add(code);
                    }

                    var attested = cell.Forms
                        .Where(f => f.Corpus != LemmaFormCorpus.Added && f.Status == LemmaFormStatus.Confirmed && string.IsNullOrEmpty(f.Suffix))
                        .OrderByDescending(f => f.Occurrences)
                        .FirstOrDefault();

                    if (attested is not null)
                    {
                        neighbours.Add(new AdditionNeighbour(attested.Code, FormFillSlots.Label(attested.Code, language, partOfSpeech), attested.Form));
                    }
                }
            }

            foreach (var code in codes)
            {
                result.TryAdd(code, (table.Id, neighbours));
            }
        }

        return result;
    }
}
