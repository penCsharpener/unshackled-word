import type { TFunction } from "i18next";
import type { ParadigmTableRow } from "@/components/ParadigmTable";
import type { GrammarSection, GrammarTable } from "./types";

/** Paradigm view of the finite tables: one table per mood × voice, or one per tense as well (roadmap 0037.3f). */
export type ParadigmView = "compact" | "perTense";

/**
 * Text of a language-neutral label key of the layout (`mood.indicative`, `case.genitive`, `pgn.singular.masculine`,
 * `section.finite`, `paradigm.form`). `short` picks the abbreviations of row and column headers ("Gen.", "2. Sg.").
 */
export function paradigmLabel(t: TFunction, key: string, short = false): string {
  const [kind, value, extra] = key.split(".");
  if (kind === "section") return t(`grammar.paradigm.section.${value}`, { defaultValue: value });
  if (kind === "paradigm") return t(`grammar.paradigm.${value}`, { defaultValue: value });
  if (kind === "pgn") {
    return `${paradigmLabel(t, `number.${value}`, true)} ${paradigmLabel(t, `gender.${extra}`, true)}`;
  }
  const long = t(`bible.grammar.${kind}.${value}`, { defaultValue: value ?? key });
  return short ? t(`grammar.paradigm.short.${kind}.${value}`, { defaultValue: long }) : long;
}

/** Caption of a table: its title keys in full ("Indikativ Aktiv"); tables without a title take the section's. */
export function tableCaption(t: TFunction, table: GrammarTable, section: GrammarSection): string {
  const keys = table.titleKeys.length > 0 ? table.titleKeys : [section.titleKey];
  return keys.map((key) => paradigmLabel(t, key)).join(" ");
}

/** The rows of a table in `ParadigmTable` shape; each form gets the id `code|form`. */
export function tableRows(t: TFunction, table: GrammarTable): ParadigmTableRow[] {
  return table.rows.map((row) => ({
    key: row.rowKey,
    label: row.labelKeys.map((key) => paradigmLabel(t, key, true)).join(" "),
    cells: row.cells.map((cell) => ({
      columnKey: cell.columnKey,
      forms: cell.forms.map((form) => ({
        id: `${form.code}|${form.form}`,
        form: form.form,
        code: form.code,
        spellings: form.spellings,
        occurrences: form.corpus === "added" ? undefined : form.occurrences,
        lxx: form.corpus === "lxx",
        proposed: form.status === "proposed",
        added: form.corpus === "added",
      })),
    })),
  }));
}

/**
 * "je Tempus": every finite table (mood × voice, tense columns) becomes one table per tense column, titled
 * "Präsens Indikativ Aktiv", with the single column "Form". Other sections stay as they are.
 */
export function splitPerTense(section: GrammarSection): GrammarSection {
  if (section.id !== "finite") return section;
  return {
    ...section,
    tables: section.tables.flatMap((table) =>
      table.columns.map((column) => ({
        ...table,
        id: `${table.id}.${column.key}`,
        titleKeys: [column.labelKey, ...table.titleKeys],
        columns: [{ key: column.key, labelKey: "paradigm.form" }],
        rows: table.rows.map((row) => ({
          ...row,
          cells: row.cells.filter((cell) => cell.columnKey === column.key),
        })),
      })),
    ),
  };
}
