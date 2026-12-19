import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import { FormError } from "@/components/FormError";
import { useGrammarRows } from "@/lib/grammar/queries";
import type { GrammarFormKeys, GrammarFormRow } from "@/lib/grammar/types";

type KeyName = keyof GrammarFormKeys;

const GREEK_KEYS: KeyName[] = [
  "tense",
  "voice",
  "mood",
  "person",
  "number",
  "gender",
  "case",
  "degree",
];
const HEBREW_KEYS: KeyName[] = [
  "stem",
  "hebrewForm",
  "person",
  "gender",
  "number",
  "state",
  "suffix",
  "degree",
];

/** Label of a decoded key; unknown values (e.g. a Hebrew suffix code) show as they are. */
const keyLabel = (t: TFunction, name: KeyName, value: string | undefined) =>
  value ? t(`bible.grammar.${name}.${value}`, { defaultValue: value }) : "";

/**
 * The raw `LemmaForms` rows of a lemma as a plain table: the "Datenzeilen" block (roadmap 0037.2f), shown at the
 * end of the page behind the switch "Datenzeilen zeigen" (0037.3f). Key columns without any value in the rows are left out.
 */
export function LemmaRowsTable({ lemmaKey, language }: { lemmaKey: string; language: string }) {
  const { t } = useTranslation();
  const rows = useGrammarRows(lemmaKey);
  const data = rows.data?.rows ?? [];
  const keyNames = (language === "grc" ? GREEK_KEYS : HEBREW_KEYS).filter((name) =>
    data.some((row) => row.keys[name]),
  );
  const hasSpellings = (row: GrammarFormRow) => row.spellings.some((s) => s !== row.form);

  return (
    <section
      aria-labelledby="grammar-rows-title"
      className="grid gap-3 rounded-lg border border-border bg-surface p-4"
    >
      <div>
        <h2 id="grammar-rows-title" className="text-lg font-semibold">
          {rows.data
            ? t("grammar.rows.titleCount", { count: data.length })
            : t("grammar.rows.title")}
        </h2>
        <p className="text-xs text-fg-muted">{t("grammar.rows.hint")}</p>
      </div>
      {rows.isError ? <FormError message={t("grammar.rows.loadFailed")} /> : null}
      {rows.isPending ? (
        <p className="text-sm text-fg-muted">{t("grammar.lemma.loading")}</p>
      ) : null}
      {rows.isSuccess && data.length === 0 ? (
        <p className="text-sm text-fg-muted">{t("grammar.rows.empty")}</p>
      ) : null}
      {data.length > 0 ? (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead>
              <tr className="border-b border-border text-fg-muted">
                {["strongs", "corpus", "status", "code", "group"].map((name) => (
                  <th key={name} scope="col" className="py-2 pr-3 font-medium">
                    {t(`grammar.rows.columns.${name}`)}
                  </th>
                ))}
                {keyNames.map((name) => (
                  <th key={name} scope="col" className="py-2 pr-3 font-medium">
                    {t(`grammar.rows.columns.${name}`)}
                  </th>
                ))}
                {["form", "formKey", "occurrences"].map((name) => (
                  <th key={name} scope="col" className="py-2 pr-3 font-medium">
                    {t(`grammar.rows.columns.${name}`)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {data.map((row) => (
                <tr
                  key={`${row.strongs}|${row.corpus}|${row.status}|${row.code}|${row.keys.suffix ?? ""}|${row.formKey}`}
                  className={`border-b border-border last:border-b-0 ${row.status === "proposed" ? "text-fg-muted" : ""}`}
                >
                  <td className="py-1.5 pr-3">{row.strongs}</td>
                  <td className="py-1.5 pr-3">{t(`grammar.rows.corpus.${row.corpus}`)}</td>
                  <td className="py-1.5 pr-3">{t(`grammar.rows.status.${row.status}`)}</td>
                  <td className="py-1.5 pr-3 whitespace-nowrap">{row.code}</td>
                  <td className="py-1.5 pr-3">
                    {t(`grammar.rows.group.${row.paradigmGroup}`, {
                      defaultValue: row.paradigmGroup,
                    })}
                  </td>
                  {keyNames.map((name) => (
                    <td key={name} className="py-1.5 pr-3">
                      {keyLabel(t, name, row.keys[name])}
                    </td>
                  ))}
                  <td lang={language} className="font-original py-1.5 pr-3 text-base">
                    {row.form}
                    {hasSpellings(row) ? (
                      <span className="text-fg-muted"> ({row.spellings.join(", ")})</span>
                    ) : null}
                  </td>
                  <td lang={language} className="font-original py-1.5 pr-3">
                    {row.formKey}
                  </td>
                  <td className="py-1.5 text-right tabular-nums">{row.occurrences}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
    </section>
  );
}
