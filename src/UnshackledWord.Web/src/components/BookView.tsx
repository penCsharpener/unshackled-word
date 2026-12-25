import { type ReactNode, useCallback, useRef } from "react";
import { useTranslation } from "react-i18next";
import type { BookGeometry, BookPageLayout } from "@/lib/bible/bookLayout";
import { pageSize } from "@/lib/bible/bookLayout";
import { BookPage } from "./BookPage";
import { BookPageBar, type BookPageBarProps } from "./BookPageBar";

/** The smallest readable size in px; a page that is then too high scrolls. */
const MIN_FONT = 12;

/** Font size in px at which the page fills the area. */
export function bookFontSize(width: number, height: number, geometry: BookGeometry): number {
  const size = pageSize(geometry);
  return Math.min(width / size.width, Math.max(height / size.height, MIN_FONT));
}

export interface BookViewProps extends BookPageBarProps {
  geometry: BookGeometry;
  /** The shown page; absent while loading or after an error (then `children` say so). */
  page?: BookPageLayout;
  range: string;
  /** Direction of the last turn: the new page slides in from that side. */
  turned?: -1 | 1;
  children?: ReactNode;
}

/**
 * The book view (roadmap 0040): as high as the window below the header, the stage "one page" as large as the area
 * allows, and the page bar. The size is written to `--book-font-size`, so resizing renders nothing anew.
 */
export function BookView({ geometry, page, range, turned, children, ...bar }: BookViewProps) {
  const { t } = useTranslation();
  const observer = useRef<ResizeObserver>(undefined);
  const area = useCallback(
    (element: HTMLDivElement | null) => {
      observer.current?.disconnect();
      if (!element) return;
      const resize = () => {
        const style = getComputedStyle(element);
        const width =
          element.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) || 0;
        const height =
          element.clientHeight - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom) ||
          0;
        if (width > 0 && height > 0) {
          element.style.setProperty(
            "--book-font-size",
            `${bookFontSize(width, height, geometry)}px`,
          );
        }
      };
      resize();
      if (typeof ResizeObserver === "undefined") return;
      observer.current = new ResizeObserver(resize);
      observer.current.observe(element);
    },
    [geometry],
  );
  return (
    <div className="book-view">
      {/* a scrolling area needs the keyboard focus to be scrollable without a mouse */}
      {/* biome-ignore lint/a11y/noNoninteractiveTabindex: see above */}
      <section ref={area} aria-label={t("bible.book.region")} tabIndex={0} className="book-area">
        {page ? (
          <div key={page.number} className="book-sheet" data-turned={turned}>
            <BookPage page={page} geometry={geometry} range={range} />
          </div>
        ) : (
          <div className="m-auto">{children}</div>
        )}
      </section>
      <BookPageBar {...bar} />
    </div>
  );
}
