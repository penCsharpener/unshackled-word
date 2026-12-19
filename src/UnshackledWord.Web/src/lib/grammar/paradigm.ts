import type { TFunction } from "i18next";
import type { ParadigmTableRow } from "@/components/ParadigmTable";
import { cellCode } from "./additionCode";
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
  if (kind === "pgn" && value && /^[123]?[mfcb][sdp]$/.test(value)) return hebrewPgn(t, value);
  if (kind === "suffix" && value) {
    return t("grammar.paradigm.suffixLabel", { pgn: hebrewPgn(t, value) });
  }
  if (kind === "pgn") {
    return `${paradigmLabel(t, `number.${value}`, true)} ${paradigmLabel(t, `gender.${extra}`, true)}`;
  }
  const long = t(`bible.grammar.${kind}.${value}`, { defaultValue: value ?? key });
  return short ? t(`grammar.paradigm.short.${kind}.${value}`, { defaultValue: long }) : long;
}

const GENDERS: Record<string, string> = { m: "masculine", f: "feminine", c: "common", b: "common" };
const NUMBERS: Record<string, string> = { s: "singular", d: "dual", p: "plural" };
const PERSONS = ["", "first", "second", "third"];

/** Hebrew person-gender-number code (`3ms`, `fp`, `1cs`; `b` = both genders) as "3. Sg. m". */
function hebrewPgn(t: TFunction, code: string): string {
  const person = /^\d/.test(code)
    ? paradigmLabel(t, `person.${PERSONS[Number(code[0])]}`, true)
    : "";
  const [gender = "", number = ""] = code.slice(-2);
  return [
    person,
    paradigmLabel(t, `number.${NUMBERS[number]}`, true),
    paradigmLabel(t, `gender.${GENDERS[gender]}`, true),
  ]
    .filter(Boolean)
    .join(" ");
}

/** Caption of a table: its title keys in full ("Indikativ Aktiv"); tables without a title take the section's. */
export function tableCaption(t: TFunction, table: GrammarTable, section: GrammarSection): string {
  const keys = table.titleKeys.length > 0 ? table.titleKeys : [section.titleKey];
  return keys.map((key) => paradigmLabel(t, key)).join(" ");
}

/** Id of a form: the morphology code and the normalised form key, as in `?form=` and the occurrences query. */
export const formId = (code: string, formKey: string, suffix?: string | null) =>
  suffix ? `${code}~${formKey}~${suffix}` : `${code}~${formKey}`;

/** Id of a cell form: a proposed LXX form gets its own id so it never selects the confirmed chip of the same spelling. */
export const cellFormId = (form: {
  code: string;
  formKey: string;
  suffix?: string | null;
  status: string;
}) => formId(form.code, form.formKey, form.suffix) + (form.status === "proposed" ? "~!p" : "");

const SUFFIX = /^\d[a-z]{2}$/;

/** Splits a `?form=` value into code and form key; null when it is not `code~formKey`. */
export function parseFormId(
  value: string | null,
): { code: string; formKey: string; suffix?: string } | null {
  if (!value) return null;
  const at = value.indexOf("~");
  if (at <= 0 || at === value.length - 1) return null;
  const rest = value.slice(at + 1);
  const last = rest.lastIndexOf("~");
  if (last > 0 && SUFFIX.test(rest.slice(last + 1))) {
    return { code: value.slice(0, at), formKey: rest.slice(0, last), suffix: rest.slice(last + 1) };
  }
  return { code: value.slice(0, at), formKey: rest };
}

export interface FormContext {
  form: string;
  code: string;
  formKey: string;
  suffix?: string;
  /** Corpus of the form; the occurrences query passes `ot` for Hebrew and Aramaic and `lxx` for LXX forms (`both`: NT and LXX merged). */
  corpus: string;
  status: "confirmed" | "proposed";
  occurrences: number;
  /** "Aorist Partizip Aktiv, Nom. Sg. m.": table caption, row and column label. */
  label: string;
  /** German gloss of the form (roadmap 0037.8), shown in the verse panel header. */
  gloss?: string;
  glossProposed?: boolean;
}

/** Caption of a form in the verse panel: participle tables read "Aorist Partizip Aktiv" (the section word after the tense). */
function contextCaption(t: TFunction, table: GrammarTable, section: GrammarSection): string {
  if (section.id !== "participle" || !table.titleKeys[0]?.startsWith("tense.")) {
    return tableCaption(t, table, section);
  }
  const [tense, ...rest] = table.titleKeys.map((key) => paradigmLabel(t, key));
  return [tense, t("bible.grammar.verbForm.participle"), ...rest].join(" ");
}

/** Finds a form by its id in the sections and describes it for the verse panel; undefined when the lemma has no such form. */
export function findFormContext(
  t: TFunction,
  sections: GrammarSection[],
  id: string,
): FormContext | undefined {
  for (const section of sections) {
    for (const table of section.tables) {
      for (const row of table.rows) {
        for (const cell of row.cells) {
          const form = cell.forms.find((f) => cellFormId(f) === id);
          if (!form) continue;
          const column =
            table.columns.length > 1
              ? table.columns.find((c) => c.key === cell.columnKey)
              : undefined;
          const parts = [
            contextCaption(t, table, section),
            [
              row.labelKeys.map((key) => paradigmLabel(t, key, true)).join(" "),
              column ? paradigmLabel(t, column.labelKey, true) : "",
            ]
              .filter(Boolean)
              .join(" "),
          ].filter(Boolean);
          return {
            form: form.form,
            code: form.code,
            formKey: form.formKey,
            suffix: form.suffix,
            corpus: form.corpus,
            status: form.status,
            occurrences: form.occurrences,
            label: parts.join(", "),
            gloss: form.gloss,
            glossProposed: form.glossStatus === "proposed",
          };
        }
      }
    }
  }
  return undefined;
}

/**
 * The rows of a table in `ParadigmTable` shape; each form gets the id `code~formKey` (also the `?form=` value of the page).
 * With `addable` (maintainers, roadmap 0037.6bf) every empty cell that stands for one verb form carries its code for the "+".
 */
export function tableRows(
  t: TFunction,
  table: GrammarTable,
  addable?: { hebrew: boolean },
  showGloss = true,
): ParadigmTableRow[] {
  return table.rows.map((row) => ({
    key: row.rowKey,
    label: row.labelKeys.map((key) => paradigmLabel(t, key, true)).join(" "),
    cells: row.cells.map((cell) => ({
      columnKey: cell.columnKey,
      addCode:
        addable && cell.forms.length === 0
          ? (cellCode(table.id, row.rowKey, cell.columnKey, addable.hebrew) ?? undefined)
          : undefined,
      forms: cell.forms.map((form) => ({
        id: cellFormId(form),
        form: form.form,
        code: form.code,
        spellings: form.spellings,
        occurrences: form.corpus === "added" ? undefined : form.occurrences,
        lxx: form.corpus === "lxx",
        proposed: form.status === "proposed",
        added: form.corpus === "added",
        gloss: showGloss ? form.gloss : undefined,
        glossProposed: showGloss && form.glossStatus === "proposed",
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
