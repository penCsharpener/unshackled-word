import { type ReactNode, useCallback, useEffect, useLayoutEffect, useRef } from "react";

/**
 * Equalises row heights per `data-row-key` for the tables that share one visual line (same top edge); a table on the
 * next line starts fresh. Exported for tests.
 */
export function alignParadigmRows(box: HTMLElement): void {
  const tables = [...box.querySelectorAll("table")];
  const rowsOf = (table: HTMLTableElement) => [
    ...table.querySelectorAll<HTMLTableRowElement>("tbody tr[data-row-key]"),
  ];
  for (const table of tables) for (const row of rowsOf(table)) row.style.height = "";
  const lines = new Map<number, HTMLTableElement[]>();
  for (const table of tables) {
    const top = Math.round(table.getBoundingClientRect().top);
    lines.set(top, [...(lines.get(top) ?? []), table]);
  }
  for (const line of lines.values()) {
    if (line.length < 2) continue;
    const max = new Map<string, number>();
    for (const table of line) {
      for (const row of rowsOf(table)) {
        const key = row.dataset.rowKey ?? "";
        max.set(key, Math.max(max.get(key) ?? 0, row.getBoundingClientRect().height));
      }
    }
    for (const table of line) {
      for (const row of rowsOf(table)) {
        const height = max.get(row.dataset.rowKey ?? "") ?? 0;
        if (height > row.getBoundingClientRect().height) row.style.height = `${height}px`;
      }
    }
  }
}

export interface ParadigmTableGroupProps {
  /** The section's `ParadigmTable`s. */
  children: ReactNode;
  /** Text direction of the line-up (`rtl` for Hebrew/Aramaic). */
  dir?: "ltr" | "rtl";
}

/**
 * Wraps the tables of one paradigm section (roadmap 0037.3f): they wrap side by side, and tables on the same line
 * share their row heights per row key, so "Gen." starts at the same height. Re-aligned after every render, when the
 * box or a table changes size (wrap changes, collapse/expand, hidden rows) and once the fonts have loaded.
 */
export function ParadigmTableGroup({ children, dir }: ParadigmTableGroupProps) {
  const box = useRef<HTMLDivElement>(null);
  const frame = useRef(0);

  const schedule = useCallback(() => {
    cancelAnimationFrame(frame.current);
    frame.current = requestAnimationFrame(() => {
      if (box.current) alignParadigmRows(box.current);
    });
  }, []);

  useLayoutEffect(() => {
    if (box.current) alignParadigmRows(box.current);
  });

  useEffect(() => {
    const element = box.current;
    if (!element) return;
    let observer: ResizeObserver | undefined;
    if (typeof ResizeObserver === "function") {
      // Observing the tables' boxes (not the rows we resize) keeps the loop finite: equal heights settle in one pass.
      observer = new ResizeObserver(schedule);
      observer.observe(element);
      for (const table of element.querySelectorAll("table")) observer.observe(table);
    }
    let cancelled = false;
    document.fonts?.ready.then(() => {
      if (!cancelled) schedule();
    });
    return () => {
      cancelled = true;
      observer?.disconnect();
      cancelAnimationFrame(frame.current);
    };
  });

  return (
    <div ref={box} dir={dir} className="flex flex-wrap items-start gap-4">
      {children}
    </div>
  );
}
