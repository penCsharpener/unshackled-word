import type { TFunction } from "i18next";
import { memo, useCallback, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useNavigate } from "react-router";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { ParadigmTable } from "@/components/ParadigmTable";
import { ParadigmTableGroup } from "@/components/ParadigmTableGroup";
import { Switch } from "@/components/Switch";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import {
  CORPUS_CHOICES,
  CORPUS_PARAM,
  type CorpusChoice,
  corpusFilter,
  corpusStats,
  PROPOSED_PARAM,
  parseCorpus,
} from "@/lib/grammar/corpus";
import { GRAMMAR_DISPLAY_KEYS, useParadigmView, useStoredFlag } from "@/lib/grammar/display";
import {
  cellFormId,
  findFormContext,
  type ParadigmView,
  paradigmLabel,
  splitPerTense,
  tableCaption,
  tableRows,
} from "@/lib/grammar/paradigm";
import type { GrammarSection } from "@/lib/grammar/types";
import { applyVariant, sectionVariants, VARIANT_PARAM } from "@/lib/grammar/variants";
import { AddFormDialog } from "./AddFormDialog";
import { FormVersePanel } from "./FormVersePanel";
import { LemmaRowsTable } from "./LemmaRowsTable";

const sectionAnchor = (id: string) => `grammar-sec-${id}`;
const ROWS_ANCHOR = "grammar-sec-rows";
const FORM_PARAM = "form";
const PAGE_PARAM = "fpage";

/** True when the form with this id is one of the section's forms. */
const sectionHasForm = (section: GrammarSection, id: string) =>
  section.tables.some((table) =>
    table.rows.some((row) =>
      row.cells.some((cell) => cell.forms.some((f) => cellFormId(f) === id)),
    ),
  );

function prepare(
  t: TFunction,
  section: GrammarSection,
  showGloss: boolean,
  addable?: { hebrew: boolean },
) {
  return section.tables.map((table) => ({
    id: table.id,
    caption: tableCaption(t, table, section),
    captionHidden: table.titleKeys.length === 0,
    deponent: table.deponent === true,
    columns: table.columns.map((column) => ({
      key: column.key,
      label: paradigmLabel(t, column.labelKey, true),
    })),
    rows: tableRows(t, table, addable, showGloss),
  }));
}

interface SectionCardProps {
  section: GrammarSection;
  hideEmpty: boolean;
  /** Display switch "Deutsch": the gloss lines of the chips. */
  showGloss: boolean;
  language: string;
  /** Id of the selected form when it is in this section, else null (a selection re-renders only the old and new section). */
  selectedFormId: string | null;
  onSelectForm: (id: string) => void;
  /** Maintainer: opens the add dialog with the cell's code, or with none from "+ Form ergänzen" (roadmap 0037.6bf). */
  onAdd?: (code: string | null) => void;
}

/** One collapsible section card ("Finite Verbformen", "Partizipien", …) with its tables side by side. */
const SectionCard = memo(function SectionCard({
  section,
  hideEmpty,
  showGloss,
  language,
  selectedFormId,
  onSelectForm,
  onAdd,
}: SectionCardProps) {
  const { t } = useTranslation();
  const hebrew = language !== "grc";
  const tables = useMemo(
    () => prepare(t, section, showGloss, onAdd ? { hebrew } : undefined),
    [t, section, showGloss, onAdd, hebrew],
  );
  const addLabel = useCallback((code: string) => t("grammar.add.cellLabel", { code }), [t]);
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
                captionHidden={table.captionHidden}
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
                selectedFormId={selectedFormId}
                onSelectForm={onSelectForm}
                onAddForm={onAdd}
                addLabel={addLabel}
              />
            ))}
          </ParadigmTableGroup>
          {onAdd ? (
            <Button size="sm" className="mt-3" onClick={() => onAdd(null)}>
              {t("grammar.add.section")}
            </Button>
          ) : null}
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

/** Textbasis (NT · LXX · beide) of a Greek lemma that has LXX forms. */
const CorpusToggle = memo(function CorpusToggle({
  value,
  onChange,
}: {
  value: CorpusChoice;
  onChange: (value: CorpusChoice) => void;
}) {
  const { t } = useTranslation();
  return (
    // biome-ignore lint/a11y/useSemanticElements: a labelled group of toggle buttons
    <div role="group" aria-label={t("grammar.paradigm.corpus.label")} className="flex gap-1">
      {CORPUS_CHOICES.map((choice) => (
        <Button
          key={choice}
          size="sm"
          aria-pressed={value === choice}
          onClick={() => onChange(choice)}
        >
          {t(`grammar.paradigm.corpus.${choice}`)}
        </Button>
      ))}
    </div>
  );
});

/** One chip per Strong's variant (`H6965`, `H6965I`, …); "alle" shows every variant, one chip narrows the tables to it. */
const VariantChips = memo(function VariantChips({
  variants,
  selected,
  onSelect,
}: {
  variants: string[];
  selected: string | null;
  onSelect: (variant: string | null) => void;
}) {
  const { t } = useTranslation();
  return (
    // biome-ignore lint/a11y/useSemanticElements: a labelled group of toggle buttons
    <div
      role="group"
      aria-label={t("grammar.paradigm.variants")}
      className="flex flex-wrap items-center gap-2"
    >
      <span className="text-xs tracking-wide text-fg-muted uppercase">
        {t("grammar.paradigm.variants")}
      </span>
      <Button
        size="sm"
        className="rounded-full"
        aria-pressed={selected === null}
        onClick={() => onSelect(null)}
      >
        {t("grammar.paradigm.variantsAll")}
      </Button>
      {variants.map((value) => (
        <Button
          key={value}
          size="sm"
          className="rounded-full"
          aria-pressed={selected === value}
          onClick={() => onSelect(selected === value ? null : value)}
        >
          {value}
        </Button>
      ))}
    </div>
  );
});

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
  /** Strong's variants of the group (the add dialog asks for one when there are several). */
  variants?: string[];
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
  variants: groupVariants = [],
}: ParadigmSectionsProps) {
  const { t } = useTranslation();
  const [view, setView] = useParadigmView();
  const [hideEmpty, setHideEmpty] = useStoredFlag(GRAMMAR_DISPLAY_KEYS.hideEmpty);
  const [showAdded, setShowAdded] = useStoredFlag(GRAMMAR_DISPLAY_KEYS.showAdded, true);
  const [showGloss, setShowGloss] = useStoredFlag(GRAMMAR_DISPLAY_KEYS.showGloss, true);
  const variants = useMemo(() => sectionVariants(sections), [sections]);
  const stats = useMemo(() => corpusStats(sections), [sections]);
  const { user } = useAuth();
  const maintainer = hasWriteRole(user);

  // The open form lives in the URL (`?form=CODE~formKey`, page `?fpage=`) so reload and back restore the panel.
  const navigate = useNavigate();
  const location = useLocation();
  const latest = useRef({ navigate, location });
  latest.current = { navigate, location };
  const params = new URLSearchParams(location.search);
  const variantParam = params.get(VARIANT_PARAM);
  const variant = variantParam && variants.includes(variantParam) ? variantParam : null;
  const corpus = stats.lxx ? parseCorpus(params.get(CORPUS_PARAM)) : "both";
  const onlyProposed = maintainer && stats.proposed && params.get(PROPOSED_PARAM) === "1";
  const visible = useMemo(
    () => applyVariant(sections, variant, corpusFilter(corpus, onlyProposed, showAdded)),
    [sections, variant, corpus, onlyProposed, showAdded],
  );
  const shown = useMemo(
    () => (view === "perTense" ? visible.map(splitPerTense) : visible),
    [visible, view],
  );
  const hasFinite = sections.some((section) => section.id === "finite");
  const selectedId = params.get(FORM_PARAM);
  const panelPage = Math.max(1, Number.parseInt(params.get(PAGE_PARAM) ?? "1", 10) || 1);
  const formContext = useMemo(
    () =>
      selectedId
        ? (findFormContext(t, visible, selectedId) ?? findFormContext(t, sections, selectedId))
        : undefined,
    [t, visible, sections, selectedId],
  );
  const selectedSection = useMemo(
    () =>
      selectedId ? shown.find((section) => sectionHasForm(section, selectedId))?.id : undefined,
    [shown, selectedId],
  );

  // Maintainer: the add dialog (a code from a cell's "+", or none from "+ Form ergänzen"); the sections only get the stable opener.
  const [adding, setAdding] = useState<{ code: string | null } | null>(null);
  const openAdd = useCallback((code: string | null) => setAdding({ code }), []);
  const closeAdd = useCallback(() => setAdding(null), []);
  const onAdd = maintainer && showAdded ? openAdd : undefined;

  /** Applies `change` to the search params; it returns whether the history entry is replaced (else a new one is pushed). */
  const update = useCallback((change: (next: URLSearchParams) => boolean) => {
    const { navigate: go, location: here } = latest.current;
    const next = new URLSearchParams(here.search);
    const replace = change(next);
    const search = next.toString();
    go(
      { search: search ? `?${search}` : "", hash: here.hash },
      { replace, preventScrollReset: true },
    );
  }, []);
  // Opening adds a history entry (back closes the panel); switching form, paging and closing replace it.
  const selectForm = useCallback(
    (id: string) =>
      update((next) => {
        const open = next.has(FORM_PARAM);
        if (next.get(FORM_PARAM) === id) next.delete(FORM_PARAM);
        else next.set(FORM_PARAM, id);
        next.delete(PAGE_PARAM);
        return open;
      }),
    [update],
  );
  const selectVariant = useCallback(
    (value: string | null) =>
      update((next) => {
        if (value) next.set(VARIANT_PARAM, value);
        else next.delete(VARIANT_PARAM);
        return true;
      }),
    [update],
  );
  const selectCorpus = useCallback(
    (value: CorpusChoice) =>
      update((next) => {
        if (value === "both") next.delete(CORPUS_PARAM);
        else next.set(CORPUS_PARAM, value);
        return true;
      }),
    [update],
  );
  const setOnlyProposed = useCallback(
    (on: boolean) =>
      update((next) => {
        if (on) next.set(PROPOSED_PARAM, "1");
        else next.delete(PROPOSED_PARAM);
        return true;
      }),
    [update],
  );
  const closePanel = useCallback(
    () =>
      update((next) => {
        next.delete(FORM_PARAM);
        next.delete(PAGE_PARAM);
        return true;
      }),
    [update],
  );
  const setPanelPage = useCallback(
    (page: number) =>
      update((next) => {
        if (page <= 1) next.delete(PAGE_PARAM);
        else next.set(PAGE_PARAM, String(page));
        return true;
      }),
    [update],
  );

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
        {stats.lxx ? (
          <div className="flex items-center gap-2">
            <span className="text-xs tracking-wide text-fg-muted uppercase">
              {t("grammar.paradigm.corpus.label")}
            </span>
            <CorpusToggle value={corpus} onChange={selectCorpus} />
          </div>
        ) : null}
        {maintainer && stats.proposed ? (
          <Switch checked={onlyProposed} onCheckedChange={setOnlyProposed} className="text-sm">
            {t("grammar.paradigm.corpus.onlyProposed")}
          </Switch>
        ) : null}
        <div className="flex items-center gap-2">
          <span className="text-xs tracking-wide text-fg-muted uppercase">
            {t("grammar.paradigm.display.label")}
          </span>
          <Switch checked={hideEmpty} onCheckedChange={setHideEmpty} className="text-sm">
            {t("grammar.paradigm.display.hideEmpty")}
          </Switch>
          {stats.gloss ? (
            <Switch checked={showGloss} onCheckedChange={setShowGloss} className="text-sm">
              {t("grammar.paradigm.display.showGloss")}
            </Switch>
          ) : null}
          {stats.added || maintainer ? (
            <Switch checked={showAdded} onCheckedChange={setShowAdded} className="text-sm">
              {t("grammar.paradigm.display.showAdded")}
            </Switch>
          ) : null}
        </div>
      </div>
      {variants.length > 1 ? (
        <VariantChips variants={variants} selected={variant} onSelect={selectVariant} />
      ) : null}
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
              showGloss={showGloss}
              language={language}
              selectedFormId={section.id === selectedSection ? selectedId : null}
              onSelectForm={selectForm}
              onAdd={onAdd}
            />
          ))}
          <RowsBlock lemmaKey={lemmaKey} language={language} count={rowCount} />
        </div>
      </div>
      {formContext ? (
        <FormVersePanel
          lemmaKey={lemmaKey}
          form={formContext}
          page={panelPage}
          onPageChange={setPanelPage}
          onClose={closePanel}
          language={language}
          variants={groupVariants}
        />
      ) : null}
      {adding ? (
        <AddFormDialog
          lemmaKey={lemmaKey}
          language={language}
          variants={groupVariants}
          variant={variant}
          fixedCode={adding.code}
          onClose={closeAdd}
        />
      ) : null}
    </div>
  );
}
