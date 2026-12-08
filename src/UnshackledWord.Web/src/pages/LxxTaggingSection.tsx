import { useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { Button } from "@/components/Button";
import { CoverageHeatmap, type HeatRow } from "@/components/CoverageHeatmap";
import { FormError } from "@/components/FormError";
import { bookName } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import { formatPercent } from "@/lib/chart";
import { chapterKey, splitIntoBlocks } from "@/lib/lxxBulk/blocks";
import { lxxCoverageKeys, useLxxCoverage } from "@/lib/lxxBulk/coverage";
import { useBulkQueue } from "@/lib/lxxBulk/queue";
import { lxxBulkSelection, useLxxBulkSelection } from "@/lib/lxxBulk/selection";
import { LxxBulkRunCard } from "./LxxBulkRunCard";

type ViewMode = "navigate" | "select";

/** Count of finished jobs: changes whenever a run of the bulk queue ends. */
const finishedJobs = (state: { jobs: readonly { status: string }[] }) =>
  state.jobs.filter((job) => !["pending", "starting", "running"].includes(job.status)).length;

/**
 * Wartung tab "LXX-Tagging" (0.20.3): books x Rahlfs chapters heatmap of the LXX tags (untagged / AI-tagged / confirmed word shares)
 * with two modes: navigation (a chapter opens `/edit/lxx/:book/:chapter`) and selection (chapters and whole books), plus the bulk
 * AI run over the selection (`LxxBulkRunCard`).
 */
export function LxxTaggingSection() {
  const { t, i18n } = useTranslation();
  const language = i18n.language;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const coverage = useLxxCoverage();
  const structure = useBibleStructure();
  const selection = useLxxBulkSelection();
  const [mode, setMode] = useState<ViewMode>("navigate");

  // A finished run changed the tags: reload the coverage (also when it ended while another tab was open).
  const finished = useBulkQueue(finishedJobs);
  useEffect(() => {
    if (finished > 0) void queryClient.invalidateQueries({ queryKey: lxxCoverageKeys.all });
  }, [finished, queryClient]);

  const chapters = coverage.data?.chapters;
  const books = structure.data;

  const rows = useMemo<HeatRow[]>(() => {
    if (!chapters || !books) return [];
    const byBook = new Map<number, HeatRow>();
    for (const c of chapters) {
      const book = books.find((b) => b.id === c.bibleBookId);
      const name = book ? bookName(book, language) : String(c.bibleBookId);
      let row = byBook.get(c.bibleBookId);
      if (!row) {
        row = { key: String(c.bibleBookId), label: name, text: name, cells: [] };
        byBook.set(c.bibleBookId, row);
      }
      row.cells.push({
        key: String(c.chapter),
        label: String(c.chapter),
        value: c.confirmed,
        total: c.words,
        parts: { ai: c.aiTagged, confirmed: c.confirmed },
        title: t("lxxBulk.heatmap.cell", {
          book: name,
          chapter: c.chapter,
          words: c.words,
          ai: c.aiTagged,
          aiPercent: formatPercent(c.aiTagged, c.words, language),
          confirmed: c.confirmed,
          confirmedPercent: formatPercent(c.confirmed, c.words, language),
        }),
      });
    }
    const list = [...byBook.values()].sort((a, b) => Number(a.key) - Number(b.key));
    for (const row of list) row.cells.sort((a, b) => Number(a.key) - Number(b.key));
    return list;
  }, [chapters, books, language, t]);

  const blocks = useMemo(
    () => (chapters ? splitIntoBlocks(chapters, selection) : []),
    [chapters, selection],
  );

  const onSelectCell = useCallback(
    (rowKey: string, cellKey: string) => {
      if (mode === "navigate") navigate(`/edit/lxx/${rowKey}/${cellKey}`);
      else lxxBulkSelection.toggle(chapterKey(Number(rowKey), Number(cellKey)));
    },
    [mode, navigate],
  );

  const onSelectRow = useCallback(
    (rowKey: string) => {
      const row = rows.find((r) => r.key === rowKey);
      if (row)
        lxxBulkSelection.toggleAll(row.cells.map((c) => chapterKey(Number(rowKey), Number(c.key))));
    },
    [rows],
  );

  const rowToggleLabel = useCallback(
    (row: HeatRow) => t("lxxBulk.heatmap.selectBook", { book: row.text ?? row.key }),
    [t],
  );

  const selecting = mode === "select";

  return (
    <section className="grid gap-4" data-testid="lxx-tagging-section">
      <div className="grid gap-1">
        <h2 className="text-lg font-semibold">{t("lxxBulk.title")}</h2>
        <p className="text-sm text-fg-muted">{t("lxxBulk.intro")}</p>
      </div>
      <fieldset className="flex flex-wrap items-center gap-1">
        <legend className="sr-only">{t("lxxBulk.mode.label")}</legend>
        {(["navigate", "select"] as const).map((value) => (
          <Button
            key={value}
            size="sm"
            variant="secondary"
            aria-pressed={mode === value}
            onClick={() => setMode(value)}
          >
            {t(`lxxBulk.mode.${value}`)}
          </Button>
        ))}
      </fieldset>
      <p className="text-sm text-fg-muted">
        {selecting ? t("lxxBulk.mode.selectHint") : t("lxxBulk.mode.navigateHint")}
      </p>
      {coverage.isError || structure.isError ? (
        <FormError message={t("lxxBulk.loadFailed")} />
      ) : rows.length === 0 ? (
        <p role="status" className="text-sm text-fg-muted">
          {coverage.isPending || structure.isPending ? t("lxxBulk.loading") : t("lxxBulk.empty")}
        </p>
      ) : (
        <CoverageHeatmap
          title={t("lxxBulk.heatmap.title")}
          rows={rows}
          mode="tagging"
          legend={t("lxxBulk.heatmap.legend")}
          legendParts={{
            none: t("lxxBulk.heatmap.none"),
            ai: t("lxxBulk.heatmap.ai"),
            confirmed: t("lxxBulk.heatmap.confirmed"),
          }}
          selection={selecting ? selection : undefined}
          onSelectCell={onSelectCell}
          onSelectRow={selecting ? onSelectRow : undefined}
          rowToggleLabel={rowToggleLabel}
          tableCaption={t("lxxBulk.heatmap.caption")}
        />
      )}
      {selecting ? (
        <div className="flex flex-wrap items-center gap-3 text-sm">
          <span role="status">
            {selection.size === 0
              ? t("lxxBulk.selection.none")
              : `${t("lxxBulk.selection.summary", { count: selection.size })} · ${t("lxxBulk.selection.runs", { count: blocks.length })}`}
          </span>
          {selection.size > 0 ? (
            <Button size="sm" variant="ghost" onClick={lxxBulkSelection.clear}>
              {t("lxxBulk.selection.clear")}
            </Button>
          ) : null}
        </div>
      ) : null}
      <LxxBulkRunCard blocks={blocks} books={books ?? []} />
    </section>
  );
}
