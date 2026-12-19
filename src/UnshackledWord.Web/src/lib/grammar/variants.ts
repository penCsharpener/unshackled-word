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

const identity = (form: GrammarCellForm) => `${form.code}~${form.formKey}~${form.suffix ?? ""}`;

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
      status: seen.status === "confirmed" || form.status === "confirmed" ? "confirmed" : "proposed",
    });
  }
  return [...merged.values()].sort((a, b) => b.occurrences - a.occurrences);
}

/**
 * The sections for the chosen variant (null = all). Identical spellings are merged; with a variant only its forms
 * remain, and columns, tables and sections that become empty disappear (rows keep listing every slot).
 */
export function applyVariant(sections: GrammarSection[], variant: string | null): GrammarSection[] {
  return sections.flatMap((section) => {
    const tables = section.tables.flatMap((table) => {
      const rows = table.rows.map((row) => ({
        ...row,
        cells: row.cells.map((cell) => ({
          ...cell,
          forms: mergeForms(variant ? cell.forms.filter((f) => f.strongs === variant) : cell.forms),
        })),
      }));
      if (!variant) return [{ ...table, rows }];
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
