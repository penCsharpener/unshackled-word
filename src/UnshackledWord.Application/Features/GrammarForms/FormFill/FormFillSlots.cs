using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Application.Features.GrammarForms.Layout;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms.FormFill;

/// <summary>Derives the empty slots of a lemma group from its paradigm layout (roadmap 0037.11, pure).</summary>
public static class FormFillSlots
{
    /// <summary>
    /// Every cell without a form of the tables the <paramref name="filter"/> selects, as a slot with its code and German label; cells that are not one verb form
    /// (nominal tables, deponent voices, suffixed Hebrew tables) are no slots. Skips slots with a proposed or confirmed addition; slots with a rejected addition and
    /// the <paramref name="answeredNone"/> codes (an earlier form-fill run answered "no such form") are skipped too unless <paramref name="includeRejected"/> (re-ask).
    /// </summary>
    public static List<FormFillSlot> Derive(IReadOnlyList<ParadigmSection> sections, string language, string partOfSpeech, FormFillTableFilter? filter,
        IEnumerable<GrammarFormAddition> additions, bool includeRejected, IReadOnlySet<string>? answeredNone = null)
    {
        var hebrew = language is LemmaLanguage.Hebrew or LemmaLanguage.Aramaic;
        var blocked = additions
            .Where(a => a.Suffix.Length == 0 && (a.Status != GrammarFormAdditionStatus.Rejected || !includeRejected))
            .Select(a => a.Code)
            .ToHashSet(StringComparer.Ordinal);

        if (!includeRejected && answeredNone is not null)
        {
            blocked.UnionWith(answeredNone);
        }

        var slots = new List<FormFillSlot>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var table in sections.SelectMany(s => s.Tables).Where(t => filter is null || filter.Matches(t.Id)))
        {
            foreach (var row in table.Rows)
            {
                foreach (var cell in row.Cells.Where(c => c.Forms.Count == 0))
                {
                    var code = FormFillSlotCode.CellCode(table.Id, row.RowKey, cell.ColumnKey, hebrew);

                    if (code is not null && !blocked.Contains(code) && seen.Add(code))
                    {
                        slots.Add(new FormFillSlot(code, Label(code, language, partOfSpeech), table.Id, row.RowKey, cell.ColumnKey));
                    }
                }
            }
        }

        return slots;
    }

    /// <summary>The decoded German label of a code, as the form-gloss package shows it.</summary>
    public static string Label(string code, string language, string partOfSpeech)
    {
        var hebrew = language is LemmaLanguage.Hebrew or LemmaLanguage.Aramaic;
        var keys = hebrew ? HebrewMorphologyDecoder.DecodeSegment(code) : GreekMorphologyDecoder.Decode(code);

        return FormGlossLabel.For(new FormGlossCandidateRow
        {
            Language = language,
            PartOfSpeech = partOfSpeech,
            Code = code,
            Tense = keys.Tense,
            Voice = keys.Voice,
            Mood = keys.Mood,
            Person = keys.Person,
            Number = keys.Number,
            Gender = keys.Gender,
            Case = keys.Case,
            Degree = keys.Degree,
            Stem = keys.Stem,
            HebrewForm = keys.HebrewForm,
            State = keys.State,
        });
    }
}
