import type { TFunction } from "i18next";
import { memo, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { ParadigmTable } from "@/components/ParadigmTable";
import { ParadigmTableGroup } from "@/components/ParadigmTableGroup";
import { Switch } from "@/components/Switch";
import { GRAMMAR_DISPLAY_KEYS, useParadigmView, useStoredFlag } from "@/lib/grammar/display";
import {
  type ParadigmView,
  paradigmLabel,
  splitPerTense,
  tableCaption,
  tableRows,
} from "@/lib/grammar/paradigm";
import type { GrammarSection } from "@/lib/grammar/types";
import { LemmaRowsTable } from "./LemmaRowsTable";

const sectionAnchor = (id: string) => `grammar-sec-${id}`;
const ROWS_ANCHOR = "grammar-sec-rows";

function prepare(t: TFunction, section: GrammarSection) {
  return section.tables.map((table) => ({
    id: table.id,
    caption: tableCaption(t, table, section),
    deponent: table.deponent === true,
    columns: table.columns.map((column) => ({
      key: column.key,
      label: paradigmLabel(t, column.labelKey, true),
    })),
    rows: tableRows(t, table),
  }));
}

interface SectionCardProps {
  section: GrammarSection;
  hideEmpty: boolean;
  language: string;
}

/** One collapsible section card ("Finite Verbformen", "Partizipien", …) with its tables side by side. */
const SectionCard = memo(function SectionCard({ section, hideEmpty, language }: SectionCardProps) {
  const { t } = useTranslation();
  const tables = useMemo(() => prepare(t, section), [t, section]);
  const dir = language === "grc" ? "ltr" : "rtl";
  const titleId = `${sectionAnchor(section.id)}-title`;
  return (
    <section
      id={sectionAnchor(section.id)}
      aria-labelledby={titleId}
      className="scroll-mt-20 rounded-lg border border-border bg-surface"
    >
      <details open>
        <summary className="paradigm-summary flex cursor-pointer items-baseline justify-between gap-2 px-4 py-3">
          <h2 id={titleId} className="text-lg font-semibold">
            {paradigmLabel(t, section.titleKey)}
          </h2>
          <span className="ms-auto text-xs text-fg-muted">
            {t("grammar.paradigm.tables", { count: tables.length })}
          </span>
        </summary>
        <div className="px-2 pb-3 sm:px-4 sm:pb-4">
          <ParadigmTableGroup dir={dir}>
            {tables.map((table) => (
              <ParadigmTable
                key={table.id}
                caption={
                  <>
                    {table.caption}
                    {table.deponent ? (
                      <span className="font-normal text-fg-muted">
                        {" · "}
                        {t("grammar.paradigm.deponent")}
                      </span>
                    ) : null}
                  </>
                }
                columns={table.columns}
                rows={table.rows}
                hideEmptyRows={hideEmpty}
                dir={dir}
                lang={language}
                emptyLabel={t("grammar.paradigm.empty")}
              />
            ))}
          </ParadigmTableGroup>
        </div>
      </details>
    </section>
  );
});

function ViewToggle({
  view,
  onChange,
}: {
  view: ParadigmView;
  onChange: (view: ParadigmView) => void;
}) {
  const { t } = useTranslation();
  return (
    // biome-ignore lint/a11y/useSemanticElements: a labelled group of toggle buttons
    <div role="group" aria-label={t("grammar.paradigm.display.view")} className="flex gap-1">
      {(["compact", "perTense"] as const).map((value) => (
        <Button key={value} size="sm" aria-pressed={view === value} onClick={() => onChange(value)}>
          {t(`grammar.paradigm.display.${value}`)}
        </Button>
      ))}
    </div>
  );
}

/** "Datenzeilen": the raw rows behind their switch, loaded only when it is on (04-paradigms.md#datenzeilen). */
function RowsBlock({
  lemmaKey,
  language,
  count,
}: {
  lemmaKey: string;
  language: string;
  count: number;
}) {
  const { t } = useTranslation();
  const [showRows, setShowRows] = useStoredFlag(GRAMMAR_DISPLAY_KEYS.showRows);
  return (
    <section
      id={ROWS_ANCHOR}
      aria-label={t("grammar.rows.title")}
      className="grid scroll-mt-20 gap-3"
    >
      <Switch
        checked={showRows}
        onCheckedChange={setShowRows}
        className="justify-self-start text-sm"
      >
        {t("grammar.paradigm.display.showRows", { count })}
      </Switch>
      {showRows ? <LemmaRowsTable lemmaKey={lemmaKey} language={language} /> : null}
    </section>
  );
}

export interface ParadigmSectionsProps {
  lemmaKey: string;
  language: string;
  sections: GrammarSection[];
  /** Number of raw rows, for the "Datenzeilen zeigen (n)" switch. */
  rowCount: number;
}

/**
 * The paradigm part of `/grammar/:lemmaKey` (roadmap 0037.3f): display controls, table of contents on wide screens,
 * one collapsible card per section and the "Datenzeilen" block at the end.
 */
export function ParadigmSections({
  lemmaKey,
  language,
  sections,
  rowCount,
}: ParadigmSectionsProps) {
  const { t } = useTranslation();
  const [view, setView] = useParadigmView();
  const [hideEmpty, setHideEmpty] = useStoredFlag(GRAMMAR_DISPLAY_KEYS.hideEmpty);
  const shown = useMemo(
    () => (view === "perTense" ? sections.map(splitPerTense) : sections),
    [sections, view],
  );
  const hasFinite = sections.some((section) => section.id === "finite");

  return (
    <div className="grid grid-cols-1 gap-4">
      <div className="flex flex-wrap items-center gap-x-6 gap-y-3">
        {hasFinite ? (
          <div className="flex items-center gap-2">
            <span className="text-xs tracking-wide text-fg-muted uppercase">
              {t("grammar.paradigm.display.view")}
            </span>
            <ViewToggle view={view} onChange={setView} />
          </div>
        ) : null}
        <div className="flex items-center gap-2">
          <span className="text-xs tracking-wide text-fg-muted uppercase">
            {t("grammar.paradigm.display.label")}
          </span>
          <Switch checked={hideEmpty} onCheckedChange={setHideEmpty} className="text-sm">
            {t("grammar.paradigm.display.hideEmpty")}
          </Switch>
        </div>
      </div>
      <div className="flex items-start gap-6">
        <nav
          aria-label={t("grammar.paradigm.sections")}
          className="sticky top-20 hidden w-48 shrink-0 text-sm lg:block"
        >
          <ul>
            {shown.map((section) => (
              <li key={section.id}>
                <a
                  href={`#${sectionAnchor(section.id)}`}
                  className="block border-s-2 border-border px-2 py-1 text-fg-muted hover:border-accent hover:text-fg"
                >
                  {paradigmLabel(t, section.titleKey)}
                </a>
              </li>
            ))}
            <li>
              <a
                href={`#${ROWS_ANCHOR}`}
                className="block border-s-2 border-border px-2 py-1 text-fg-muted hover:border-accent hover:text-fg"
              >
                {t("grammar.rows.title")}
              </a>
            </li>
          </ul>
        </nav>
        <div className="grid min-w-0 flex-1 grid-cols-1 gap-4">
          {shown.length === 0 ? <EmptyState>{t("grammar.paradigm.noForms")}</EmptyState> : null}
          {shown.map((section) => (
            <SectionCard
              key={section.id}
              section={section}
              hideEmpty={hideEmpty}
              language={language}
            />
          ))}
          <RowsBlock lemmaKey={lemmaKey} language={language} count={rowCount} />
        </div>
      </div>
    </div>
  );
}
