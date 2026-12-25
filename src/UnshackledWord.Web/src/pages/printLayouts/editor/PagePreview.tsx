import { memo, useCallback, useRef } from "react";
import { useTranslation } from "react-i18next";
import { BookPage } from "@/components/BookPage";
import {
  type BookGeometry,
  type BookPageLayout,
  pageSize,
  usedLines,
} from "@/lib/bible/bookLayout";

export interface PagePreviewProps {
  page: BookPageLayout;
  geometry: BookGeometry;
  range: string;
  /** Lines the columns of this page have. */
  lines: number;
  /** Per column: its start is only computed. */
  estimated: readonly boolean[];
  /** Heading and accessible name, e.g. "Bisher"; default "Vorschau". */
  title?: string;
}

/** The page as readers see it, as wide as the room for it, with its lines numbered and those of each column counted. */
export const PagePreview = memo(function PagePreview({
  page,
  geometry,
  range,
  lines,
  estimated,
  title,
}: PagePreviewProps) {
  const { t } = useTranslation();
  const heading = title ?? t("printPage.preview");
  const { width, height } = pageSize(geometry);
  const observer = useRef<ResizeObserver>(undefined);
  const fit = useCallback(
    (element: HTMLDivElement | null) => {
      observer.current?.disconnect();
      if (!element) return;
      const resize = () => {
        if (element.clientWidth <= 0) return;
        // as wide as its place, but the whole page stays in the window; the border takes two pixels
        const font = Math.min(
          (element.clientWidth - 2) / width,
          Math.max(window.innerHeight * 0.75, 320) / height,
        );
        element.style.setProperty("--book-font-size", `${font}px`);
      };
      resize();
      if (typeof ResizeObserver === "undefined") return;
      observer.current = new ResizeObserver(resize);
      observer.current.observe(element);
    },
    [width, height],
  );
  return (
    <section aria-label={heading} className="flex min-w-0 flex-col gap-2">
      <h2 className="text-lg font-semibold">{heading}</h2>
      <ul className="text-sm">
        {page.columns.map((column, i) => (
          // biome-ignore lint/suspicious/noArrayIndexKey: a page has its columns in place
          <li key={i}>
            {t("printPage.columnLines", {
              column: i + 1,
              used: usedLines(column.lines),
              of: lines,
            })}
            {estimated[i] && ` (${t("printPage.estimated")})`}
            {column.overflow && (
              <strong role="status" className="ml-2 font-semibold text-accent">
                {t("printPage.tooLong", { count: column.overflow })}
              </strong>
            )}
          </li>
        ))}
      </ul>
      <div ref={fit} className="overflow-x-auto">
        <BookPage page={page} geometry={geometry} range={range} ruler />
      </div>
    </section>
  );
});
