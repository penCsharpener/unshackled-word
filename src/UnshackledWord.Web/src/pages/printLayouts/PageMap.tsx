import { useCallback, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { CoverageHeatmap, type HeatRow } from "@/components/CoverageHeatmap";
import { Tabs } from "@/components/Tabs";
import { useBibleStructure } from "@/lib/bible/queries";
import { type PageStatus, pagesByBook } from "@/lib/printLayouts/editionPages";
import { usePrintColumns } from "@/lib/printLayouts/queries";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { printPagePath } from "./PrintPageEditor";

const FIRST_NT_BOOK = 40;
const TESTAMENTS = ["ot", "nt"] as const;
type Testament = (typeof TESTAMENTS)[number];

const testamentOf = (bookId: number): Testament => (bookId < FIRST_NT_BOOK ? "ot" : "nt");
const recordedOf = (pages: Iterable<PageStatus>) => [...pages].filter((p) => p.recorded > 0).length;

/** Which pages of an edition are recorded: one row per Bible book, one cell per page. `canOpen`: a cell opens the page editor. */
export function PageMap({ layout, canOpen }: { layout: PrintLayout; canOpen: boolean }) {
  const { t, i18n } = useTranslation();
  const language = i18n.language;
  const navigate = useNavigate();
  const columns = usePrintColumns(layout.id);
  const structure = useBibleStructure();
  const [chosen, setChosen] = useState<Testament>();

  const maps = useMemo(() => {
    if (!columns.data || !structure.data) return undefined;
    const names = new Map(
      structure.data.map((b) => [b.id, language.startsWith("de") ? b.nameDe : b.nameEn]),
    );
    const titleOf = (page: PageStatus) => {
      const place = t(page.estimated ? "printLayouts.map.fromEstimated" : "printLayouts.map.from", {
        book: names.get(Math.floor(page.hebRefId / 1_000_000)) ?? "",
        chapter: Math.floor(page.hebRefId / 1000) % 1000,
        verse: page.hebRefId % 1000,
      });
      const state =
        page.check > 0
          ? "check"
          : page.recorded === 0
            ? "none"
            : page.recorded < page.columns
              ? "part"
              : "done";
      return t("printLayouts.map.cell", {
        page: page.number,
        place,
        state: t(`printLayouts.map.state.${state}`, { done: page.recorded, total: page.columns }),
      });
    };
    const result = {
      ot: { rows: [] as HeatRow[], pages: new Set<PageStatus>() },
      nt: { rows: [] as HeatRow[], pages: new Set<PageStatus>() },
    };
    for (const { bookId, pages } of pagesByBook(columns.data, Math.max(...names.keys()))) {
      const map = result[testamentOf(bookId)];
      const name = names.get(bookId) ?? String(bookId);
      const done = recordedOf(pages);
      for (const page of pages) map.pages.add(page);
      map.rows.push({
        key: String(bookId),
        text: t("printLayouts.map.book", { book: name, done, total: pages.length }),
        label: (
          <span className="flex justify-between gap-2" title={name}>
            <span className="truncate">{name}</span>
            <span className="shrink-0 tabular-nums text-fg-muted">
              {done}/{pages.length}
            </span>
          </span>
        ),
        cells: pages.map((page) => ({
          key: String(page.number),
          label: String(page.number),
          value: page.recorded,
          total: page.columns,
          parts: { ai: page.check, confirmed: page.recorded - page.check },
          title: titleOf(page),
        })),
      });
    }
    return result;
  }, [columns.data, structure.data, language, t]);

  const onSelectCell = useCallback(
    (_book: string, page: string) => navigate(printPagePath(layout.id, Number(page))),
    [navigate, layout.id],
  );

  if (columns.isError || structure.isError) {
    return (
      <p role="status" className="text-sm text-fg-muted">
        {t("printLayouts.map.loadFailed")}
      </p>
    );
  }
  if (!maps) return null;
  const available = TESTAMENTS.filter((key) => maps[key].rows.length > 0);
  // until one is chosen: the first with recorded pages
  const active = chosen ?? available.find((key) => recordedOf(maps[key].pages) > 0) ?? available[0];
  if (!active) return null;
  const { rows, pages } = maps[active];
  return (
    <section className="@container flex flex-col gap-3" aria-labelledby="print-page-map">
      <div className="flex flex-col gap-1">
        <h2 id="print-page-map" className="text-lg font-semibold">
          {t("printLayouts.map.title")}
        </h2>
        <p className="text-sm text-fg-muted">
          {t("printLayouts.map.hint")}
          {canOpen ? ` ${t("printLayouts.map.openHint")}` : null}
        </p>
      </div>
      <Tabs
        idPrefix="print-page-map"
        label={t("printLayouts.map.title")}
        tabs={available.map((key) => ({ key, label: t(`printLayouts.map.${key}`) }))}
        active={active}
        onChange={(key) => setChosen(key as Testament)}
      >
        <CoverageHeatmap
          key={active}
          title={t("printLayouts.map.summary", {
            done: recordedOf(pages).toLocaleString(language),
            total: pages.size.toLocaleString(language),
          })}
          rows={rows}
          mode="tagging"
          legendParts={{
            none: t("printLayouts.map.state.none"),
            ai: t("printLayouts.map.legendCheck"),
            confirmed: t("printLayouts.map.state.done"),
          }}
          legend={t("printLayouts.map.legend")}
          onSelectCell={canOpen ? onSelectCell : undefined}
          tableCaption={t("printLayouts.map.title")}
        />
      </Tabs>
    </section>
  );
}
