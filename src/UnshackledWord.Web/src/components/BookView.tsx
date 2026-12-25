import {
  type DOMAttributes,
  type ReactNode,
  useCallback,
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
} from "react";
import { useTranslation } from "react-i18next";
import { useBookInput } from "@/lib/bible/bookInput";
import {
  activeWordIn,
  type BookGeometry,
  type BookPageLayout,
  type BookWord,
  PAGE_METRICS,
} from "@/lib/bible/bookLayout";
import {
  type BookPosition,
  type BookStage,
  bookFontSize,
  bookOffset,
  bookWindow,
  lastPosition,
  lineTop,
  MIN_BOOK_FONT,
  pickBookStage,
  positionOfWord,
  spreadStart,
  stepBook,
  visibleWords,
} from "@/lib/bible/bookStage";
import { visibleBottom } from "@/lib/bible/revealWord";
import { BookPage, type BookPageContent } from "./BookPage";
import { BookPageBar } from "./BookPageBar";

export interface BookViewProps {
  /** The open Bible book: a new one is a new open book, never a slide. */
  bookId: number;
  geometry: BookGeometry;
  /** Most pages at once. */
  maxPages?: 1 | 2;
  /** Smallest font in px; below it less of the book is shown. */
  minFont?: number;
  /** The laid out Bible book and its words; absent while loading or after an error (then `children` say so). */
  pages?: BookPageLayout[];
  words?: readonly BookWord[];
  /** Index of the active word, which stays visible; "end" shows the last part of the book. */
  anchor: number | "end";
  /** Passage on a page, printed in its head. */
  rangeOf: (page: BookPageLayout) => string;
  hasPreviousBook: boolean;
  hasNextBook: boolean;
  /** The reader turned: the new active word. */
  onMove: (word: number) => void;
  /** The reader turned over an end of the Bible book. */
  onLeave: (step: -1 | 1) => void;
  /** Words and numbers of the pages; absent: plain text. */
  content?: BookPageContent;
  /** Laid over the view, never part of its layout: notices. */
  overlay?: ReactNode;
  /** Changes when the address was followed (not turned): the active word is scrolled to in a page that is too high. */
  arrival?: string;
  /** Words `start` (inclusive) to `end` (exclusive) of the shown part; stable. */
  onShow?: (start: number, end: number) => void;
  /** `←` / `→`, before they turn or scroll; true = used otherwise. */
  onArrow?: (step: -1 | 1) => boolean;
  /** Handlers of the area around the pages: ticking verses by their margin numbers. */
  areaProps?: DOMAttributes<HTMLElement>;
  /** Between the area and the page bar: the chip of the search marks and notices. */
  strip?: ReactNode;
  children?: ReactNode;
}

/**
 * The book view (roadmap 0040): as high as the window below the header, two pages, one page or one column as large as
 * the area allows (`pickBookStage`), turning and the page bar. Size and position are written to CSS custom properties,
 * so resizing within a stage renders nothing anew.
 */
export function BookView({
  bookId,
  geometry,
  maxPages = 2,
  minFont = MIN_BOOK_FONT,
  pages,
  words,
  anchor,
  rangeOf,
  hasPreviousBook,
  hasNextBook,
  onMove,
  onLeave,
  content,
  overlay,
  arrival,
  onShow,
  onArrow,
  areaProps,
  strip: notices,
  children,
}: BookViewProps) {
  const { t } = useTranslation();
  const [stage, setStage] = useState<BookStage>("page");
  /** Direction of the last turn: a newly opened spread slides in from that side. */
  const [turned, setTurned] = useState<-1 | 1>();
  const area = useRef<HTMLElement>(null);
  const strip = useRef<HTMLDivElement>(null);
  const size = useRef<{ width: number; font: number; stage: BookStage }>(undefined);
  /** A turn whose new part is not shown yet. */
  const turning = useRef<-1 | 1>(undefined);
  const spread = useRef<string>(undefined);

  const ready = !!pages?.length && !!words;
  const position: BookPosition | undefined = ready
    ? anchor === "end"
      ? lastPosition(pages)
      : positionOfWord(pages, anchor)
    : undefined;

  const latest = useRef({ pages, words, position, stage, anchor, onMove, onLeave, geometry });
  latest.current = { pages, words, position, stage, anchor, onMove, onLeave, geometry };
  const books = useRef({ hasPreviousBook, hasNextBook });
  books.current = { hasPreviousBook, hasNextBook };

  const place = useCallback(() => {
    const { position, geometry } = latest.current;
    const now = size.current;
    if (!position || !now || !strip.current) return;
    const shownWidth = bookWindow(now.stage, geometry, now.width, now.font);
    const x = bookOffset(now.stage, position, geometry, shownWidth, now.font);
    strip.current.style.setProperty("--book-x", `${x}px`);
    strip.current.parentElement?.style.setProperty("--book-window", `${shownWidth}px`);
    // the columns of which only the edge is seen are out of reach
    for (const [index, page] of Array.from(strip.current.children).entries()) {
      const shown = spreadStart(position.page) + index === position.page;
      for (const [column, element] of page.querySelectorAll(".book-column").entries()) {
        element.toggleAttribute(
          "inert",
          now.stage === "column" && shown && column !== position.column,
        );
      }
    }
  }, []);

  /**
   * Scrolls a page that is too high to the line of the active word, unless it is visible. `partly`: a line that is cut
   * off counts as visible, so that choosing a word there moves nothing.
   */
  const reveal = useCallback((partly = false) => {
    const { pages, position, anchor } = latest.current;
    const element = area.current;
    const now = size.current;
    const sheet = strip.current?.parentElement;
    if (!pages || !position || anchor === "end" || !element || !now || !sheet) return;
    const top = sheet.offsetTop + lineTop(pages, position, anchor) * now.font;
    const bottom = top + PAGE_METRICS.lineHeight * now.font;
    // the study sheet covers the bottom of the area
    const covered = Math.max(0, element.getBoundingClientRect().bottom - visibleBottom());
    const height = element.clientHeight - covered;
    const from = element.scrollTop;
    const hidden = partly
      ? bottom <= from || top >= from + height
      : top < from || bottom > from + height;
    if (hidden) {
      element.scrollTop = Math.max(0, top - height / 3);
    }
  }, []);

  const observer = useRef<ResizeObserver>(undefined);
  const measure = useCallback(
    (element: HTMLElement | null) => {
      area.current = element;
      observer.current?.disconnect();
      if (!element) return;
      const resize = () => {
        const style = getComputedStyle(element);
        const width =
          element.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) || 0;
        const height =
          element.clientHeight - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom) ||
          0;
        if (width <= 0 || height <= 0) return;
        const next = pickBookStage(width, height, geometry, minFont, maxPages);
        const font = bookFontSize(width, height, geometry, next, minFont);
        const before = size.current;
        size.current = { width, font, stage: next };
        element.style.setProperty("--book-font-size", `${font}px`);
        strip.current?.removeAttribute("data-slide");
        setStage(next);
        // a new stage is placed after its rendering
        if (before && before.stage !== next) return;
        place();
        if (before?.font !== font) reveal();
      };
      resize();
      if (typeof ResizeObserver === "undefined") return;
      observer.current = new ResizeObserver(resize);
      observer.current.observe(element);
    },
    [geometry, maxPages, minFont, place, reveal],
  );

  const shown = position && `${stage}:${position.page}:${position.column}`;
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs when another part is shown
  useLayoutEffect(() => {
    const { position } = latest.current;
    if (!position || !strip.current || !area.current) return;
    const turn = turning.current;
    turning.current = undefined;
    const open = `${bookId}-${spreadStart(position.page)}`;
    // within the open book the pages slide; a new spread has its own entrance
    strip.current.toggleAttribute("data-slide", !!turn && spread.current === open);
    spread.current = open;
    place();
    if (turn) area.current.scrollTop = turn > 0 ? 0 : area.current.scrollHeight;
    else reveal(true);
  }, [shown, pages]);

  // biome-ignore lint/correctness/useExhaustiveDependencies: once per followed link
  useLayoutEffect(() => {
    reveal();
  }, [arrival]);

  const onShown = useRef(onShow);
  onShown.current = onShow;
  // biome-ignore lint/correctness/useExhaustiveDependencies: reports when another part is shown
  useLayoutEffect(() => {
    const { pages, position, stage } = latest.current;
    if (!pages || !position) return;
    const { start, end } = visibleWords(pages, position, stage);
    onShown.current?.(start, end);
  }, [shown, pages]);

  const move = useCallback((target: BookPosition) => {
    const { pages, words, stage, onMove } = latest.current;
    if (!pages || !words) return;
    const { start, end } = visibleWords(pages, target, stage);
    onMove(activeWordIn(words, start, end));
  }, []);

  const step = useCallback(
    (direction: -1 | 1) => {
      const { pages, position, stage, onLeave } = latest.current;
      if (!pages || !position) return;
      const target = stepBook(pages, position, stage, direction);
      const leaves = direction > 0 ? books.current.hasNextBook : books.current.hasPreviousBook;
      if (!target && !leaves) return;
      turning.current = direction;
      setTurned(direction);
      // a focused word leaves with its page (removed or inert): the area keeps the place in the tab order
      if (strip.current?.contains(document.activeElement)) {
        area.current?.focus({ preventScroll: true });
      }
      if (target) move(target);
      else onLeave(direction);
    },
    [move],
  );
  useBookInput(area, step, onArrow);

  // the last part of the previous book is only known after its layout: then the address follows it
  const arrivedAtEnd = anchor === "end" && ready;
  // biome-ignore lint/correctness/useExhaustiveDependencies: once per arrival
  useEffect(() => {
    const { pages } = latest.current;
    if (arrivedAtEnd && pages) move(lastPosition(pages));
  }, [arrivedAtEnd, pages]);

  const canTurn = (direction: -1 | 1) =>
    !!position &&
    (!!stepBook(pages as BookPageLayout[], position, stage, direction) ||
      (direction > 0 ? hasNextBook : hasPreviousBook));

  let label = "";
  let sheet: ReactNode;
  if (ready && position) {
    const first = spreadStart(position.page);
    const current = pages[position.page] as BookPageLayout;
    if (stage === "two") {
      const right = pages[first + 1];
      const from = (pages[first] as BookPageLayout).number;
      label = right
        ? t("bible.book.spread", { from, to: right.number })
        : t("bible.book.single", { page: from });
    } else {
      label = t(current.number % 2 === 1 ? "bible.book.positionLeft" : "bible.book.positionRight", {
        page: current.number,
      });
      if (stage === "column" && geometry.columns === 2) {
        label = t("bible.book.column", { position: label, column: position.column + 1 });
      }
    }
    sheet = (
      <div key={`${bookId}-${first}`} className="book-sheet" data-turned={turned}>
        <div ref={strip} className="book-strip">
          {[first, first + 1].map((index) => {
            const page = pages[index];
            return (
              <div
                key={index}
                aria-hidden={stage !== "two" && index !== position.page}
                inert={stage !== "two" && index !== position.page}
              >
                <BookPage
                  page={page}
                  geometry={geometry}
                  range={page ? rangeOf(page) : ""}
                  content={content}
                />
              </div>
            );
          })}
        </div>
      </div>
    );
  }

  return (
    <div className="book-view">
      {/* a scrolling area needs the keyboard focus to be scrollable without a mouse */}
      <section
        {...areaProps}
        ref={measure}
        aria-label={t("bible.book.region")}
        // biome-ignore lint/a11y/noNoninteractiveTabindex: see above
        tabIndex={0}
        className="book-area"
      >
        {sheet ?? <div className="m-auto">{children}</div>}
      </section>
      {notices && <div className="book-notices">{notices}</div>}
      <BookPageBar label={label} canPrevious={canTurn(-1)} canNext={canTurn(1)} onTurn={step} />
      {overlay}
    </div>
  );
}
