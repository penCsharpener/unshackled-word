import type { GrammarCellForm, GrammarSection } from "./types";

/** URL param of the chosen Strong's variant chip (`?variant=H6965I`); absent means all variants. */
export const VARIANT_PARAM = "variant";

/** The distinct Strong's variants of the forms in the sections, sorted; fewer than two means there is nothing to choose. */
export function sectionVariants(sections: GrammarSection[]): string[] {
  const found = new Set<string>();
  for (const section of sections) {
    for (const table of section.tables) {
      for (const row of table.rows) {
        for (const cell of row.cells) {
          for (const form of cell.forms) if (form.strongs) found.add(form.strongs);
        }
      }
    }
  }
  return [...found].sort();
}

/** Proposed LXX forms never merge with confirmed ones: they stay their own (grey italic) chip. */
const identity = (form: GrammarCellForm) =>
  `${form.code}~${form.formKey}~${form.suffix ?? ""}~${form.status === "proposed" ? "p" : ""}`;

/** A cell lists one form per variant, so identical spellings repeat: they become one form with the summed count. */
function mergeForms(forms: GrammarCellForm[]): GrammarCellForm[] {
  const merged = new Map<string, GrammarCellForm>();
  for (const form of forms) {
    const key = identity(form);
    const seen = merged.get(key);
    if (!seen) {
      merged.set(key, form);
      continue;
    }
    merged.set(key, {
      ...seen,
      occurrences: seen.occurrences + form.occurrences,
      spellings: [...new Set([...seen.spellings, ...form.spellings])],
      // an NT and an LXX form of the same spelling become one chip (corpus "both")
      corpus: seen.corpus === form.corpus ? seen.corpus : "both",
    });
  }
  return [...merged.values()].sort((a, b) => b.occurrences - a.occurrences);
}

/**
 * The sections for the chosen variant (null = all) and the `keep` predicate (corpus switch, "nur vorgeschlagene").
 * Identical spellings are merged; with a filter only the matching forms remain, and columns, tables and sections that become empty disappear (rows keep listing every slot).
 */
export function applyVariant(
  sections: GrammarSection[],
  variant: string | null,
  keep?: (form: GrammarCellForm) => boolean,
): GrammarSection[] {
  const filtered = variant !== null || keep !== undefined;
  const wanted = (f: GrammarCellForm) => (!variant || f.strongs === variant) && (keep?.(f) ?? true);
  return sections.flatMap((section) => {
    const tables = section.tables.flatMap((table) => {
      const rows = table.rows.map((row) => ({
        ...row,
        cells: row.cells.map((cell) => ({
          ...cell,
          forms: mergeForms(filtered ? cell.forms.filter(wanted) : cell.forms),
        })),
      }));
      if (!filtered) return [{ ...table, rows }];
      const used = new Set(
        rows.flatMap((r) => r.cells.filter((c) => c.forms.length > 0)).map((c) => c.columnKey),
      );
      if (used.size === 0) return [];
      return [
        {
          ...table,
          columns: table.columns.filter((c) => used.has(c.key)),
          rows: rows.map((r) => ({ ...r, cells: r.cells.filter((c) => used.has(c.columnKey)) })),
        },
      ];
    });
    return tables.length > 0 ? [{ ...section, tables }] : [];
  });
}
