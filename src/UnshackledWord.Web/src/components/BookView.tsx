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
  pageSide,
} from "@/lib/bible/bookLayout";
import type { BookText } from "@/lib/bible/bookSettings";
import {
  alignsRight,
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
  spreadShift,
  spreadStart,
  stepBook,
  visibleWords,
  wordSpan,
} from "@/lib/bible/bookStage";
import { anchorShift, createBookZoom, type ZoomAnchor } from "@/lib/bible/bookZoom";
import { useLightTheme } from "@/lib/bible/lightSurfaces";
import { visibleBottom } from "@/lib/bible/revealWord";
import { BookPage, type BookPageContent } from "./BookPage";
import { BookPageBar } from "./BookPageBar";

/** A page of a printed edition that is turned to before its words are known. */
export interface BookPlace {
  page: number;
  last: boolean;
  /** Asked for by its number: the active word is one of this page, also with two pages shown. */
  exact?: boolean;
}

export interface BookViewProps {
  /**
   * The open book: a new one is never a slide. The Bible book in the free layout; one value for a printed edition, whose
   * pages keep their numbers across Bible books.
   */
  bookId: number;
  geometry: BookGeometry;
  /** Most pages at once. */
  maxPages?: 1 | 2;
  /** Smallest font in px; below it less of the book is shown. */
  minFont?: number;
  /** The laid out pages (of a Bible book, or a part of a printed edition) and their words; absent while loading or after an error (then `children` say so). */
  pages?: BookPageLayout[];
  words?: readonly BookWord[];
  /**
   * Index of the active word, which stays visible; "end" shows the last part of the laid out pages, a place a numbered
   * page (its last column with `last`). Both are reported back by `onMove` as soon as the pages are laid out.
   */
  anchor: number | "end" | BookPlace;
  /** Passage on a page, printed in its head. */
  rangeOf: (page: BookPageLayout) => string;
  /** There is more before the first and after the last laid out page. */
  hasPreviousBook: boolean;
  hasNextBook: boolean;
  /** The reader turned: the new active word. */
  onMove: (word: number) => void;
  /** The reader turned over an end of the laid out pages. */
  onLeave: (step: -1 | 1) => void;
  /** Words and numbers of the pages; absent: plain text. */
  content?: BookPageContent;
  /** Where a shown printed page is recorded, for the link in the page bar. */
  recordHref?: (page: number) => string;
  /** Texts to choose from in the page bar (`uw.book.text`); absent: no switch. Stable. */
  texts?: readonly BookText[];
  /** At the left of the page bar; stable, the bar is memoised. */
  barStart?: ReactNode;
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

/** Box on the screen of the characters of a line's text, without what hangs in its margin. */
function textBox(line: Element, from: number, length: number): DOMRect | undefined {
  const range = document.createRange();
  const texts = document.createTreeWalker(line, NodeFilter.SHOW_TEXT, (node) =>
    node.parentElement?.closest(".book-margin, .book-chapter")
      ? NodeFilter.FILTER_REJECT
      : NodeFilter.FILTER_ACCEPT,
  );
  let seen = 0;
  let started = false;
  for (let node = texts.nextNode(); node; node = texts.nextNode()) {
    const size = node.textContent?.length ?? 0;
    if (!started && from < seen + size) {
      range.setStart(node, from - seen);
      started = true;
    }
    if (started && from + length <= seen + size) {
      range.setEnd(node, from + length - seen);
      return range.getBoundingClientRect?.();
    }
    seen += size;
  }
}

function positionOf(pages: readonly BookPageLayout[], anchor: BookViewProps["anchor"]) {
  if (typeof anchor === "number") return positionOfWord(pages, anchor);
  if (anchor === "end") return lastPosition(pages);
  const page = pages.findIndex((p) => p.number === anchor.page);
  if (page < 0) return lastPosition(pages);
  const columns = pages[page]?.columns ?? [];
  const holds = (c: { start: number; end: number }) => c.end > c.start;
  const column = anchor.last ? columns.findLastIndex(holds) : columns.findIndex(holds);
  return { page, column: Math.max(0, column) };
}

/** Page number of the left page of the spread holding a page: names the open spread. */
function spreadNumber(pages: readonly BookPageLayout[], page: number) {
  const left = spreadStart(page, spreadShift(pages));
  return pages[left]?.number ?? (pages[0]?.number ?? 1) - 1;
}

/**
 * The book view (roadmap 0040): as high as the window below the header, two pages, one page or one column as large as
 * the area allows (`pickBookStage`), turning and the page bar. Size and position are written to CSS custom properties,
 * so resizing within a stage renders nothing anew. The same holds for the zoom (roadmap 0042), which multiplies the
 * chosen size and makes the area scroll in both directions.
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
  recordHref,
  texts,
  barStart,
  arrival,
  onShow,
  onArrow,
  areaProps,
  strip: notices,
  children,
}: BookViewProps) {
  const { t } = useTranslation();
  const theme = useLightTheme();
  const [stage, setStage] = useState<BookStage>("page");
  /** Direction of the last turn: a newly opened spread slides in from that side. */
  const [turned, setTurned] = useState<-1 | 1>();
  const area = useRef<HTMLElement>(null);
  const strip = useRef<HTMLDivElement>(null);
  const size = useRef<{ width: number; font: number; stage: BookStage }>(undefined);
  const [zoom] = useState(createBookZoom);
  /** Width of the area's vertical scrollbar at 100 %. */
  const scrollbar = useRef(0);
  /** A turn whose new part is not shown yet. */
  const turning = useRef<-1 | 1>(undefined);
  const spread = useRef<string>(undefined);

  const ready = !!pages?.length && !!words;
  const position: BookPosition | undefined = ready ? positionOf(pages, anchor) : undefined;

  const latest = useRef({ pages, words, position, stage, anchor, onMove, onLeave, geometry });
  latest.current = { pages, words, position, stage, anchor, onMove, onLeave, geometry };
  const books = useRef({ hasPreviousBook, hasNextBook });
  books.current = { hasPreviousBook, hasNextBook };

  const place = useCallback(() => {
    const { position, geometry } = latest.current;
    const now = size.current;
    if (!position || !now || !strip.current) return;
    const font = now.font * zoom.get();
    const shownWidth = bookWindow(now.stage, geometry, now.width * zoom.get(), font);
    const shift = spreadShift(latest.current.pages ?? []);
    const x = bookOffset(now.stage, position, geometry, shownWidth, font, shift);
    strip.current.style.setProperty("--book-x", `${x}px`);
    strip.current.parentElement?.style.setProperty("--book-window", `${shownWidth}px`);
    // the columns of which only the edge is seen are out of reach
    for (const [index, page] of Array.from(strip.current.children).entries()) {
      const shown = spreadStart(position.page, shift) + index === position.page;
      for (const [column, element] of page.querySelectorAll(".book-column").entries()) {
        element.toggleAttribute(
          "inert",
          now.stage === "column" && shown && column !== position.column,
        );
      }
    }
  }, [zoom]);

  /**
   * Scrolls a page that is too high to the line of the active word, unless it is visible. `partly`: a line that is cut
   * off counts as visible, so that choosing a word there moves nothing.
   */
  const reveal = useCallback(
    (partly = false) => {
      const { pages, position, anchor } = latest.current;
      const element = area.current;
      const now = size.current;
      const sheet = strip.current?.parentElement;
      if (!pages || !position || typeof anchor !== "number" || !element || !now || !sheet) return;
      const font = now.font * zoom.get();
      const top = sheet.offsetTop + lineTop(pages, position, anchor) * font;
      const bottom = top + PAGE_METRICS.lineHeight * font;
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
      if (zoom.get() === 1) return;
      // a zoomed page is wider than the area: also sideways to the word
      const span = wordSpan(pages, position, anchor);
      const line =
        span &&
        sheet
          .querySelectorAll(".book-strip > div")
          [position.page - spreadStart(position.page, spreadShift(pages))]?.querySelectorAll(
            ".book-column",
          )
          [position.column]?.children.item(span.row);
      const word = line && textBox(line, span.from, span.length);
      if (!word) return;
      const box = element.getBoundingClientRect();
      const outside = partly
        ? word.right <= box.left || word.left >= box.right
        : word.left < box.left || word.right > box.right;
      if (outside) element.scrollLeft += word.left - box.left - element.clientWidth / 3;
    },
    [zoom],
  );

  /** Applies a new zoom to the shown pages, keeping the anchored point (else the middle) where it is. */
  const applyZoom = useCallback(
    (value: number, anchor?: ZoomAnchor) => {
      const element = area.current;
      const now = size.current;
      if (!element || !now) return;
      const sheet = strip.current?.parentElement;
      const box = element.getBoundingClientRect();
      const centre = { x: box.left + box.width / 2, y: box.top + box.height / 2 };
      const before = sheet?.getBoundingClientRect();
      // neither a slide nor the entrance of a spread moves the page under the pointer
      strip.current?.removeAttribute("data-slide");
      sheet?.removeAttribute("data-turned");
      element.toggleAttribute("data-zoom", value > 1);
      element.style.setProperty("--book-font-size", `${now.font * value}px`);
      place();
      if (sheet && before) {
        const after = sheet.getBoundingClientRect();
        const shift = anchorShift(before, after, anchor ?? { from: centre, to: centre });
        element.scrollLeft += shift.x;
        element.scrollTop += shift.y;
      }
      if (value === 1) element.scrollLeft = 0;
    },
    [place],
  );
  useLayoutEffect(() => zoom.subscribe(applyZoom), [zoom, applyZoom]);

  const observer = useRef<ResizeObserver>(undefined);
  const measure = useCallback(
    (element: HTMLElement | null) => {
      area.current = element;
      observer.current?.disconnect();
      if (!element) return;
      const resize = () => {
        const style = getComputedStyle(element);
        // a zoomed page brings scrollbars, which must not change the size it is zoomed from
        const zoomed = zoom.get() > 1;
        if (!zoomed && element.offsetWidth) {
          scrollbar.current = element.offsetWidth - element.clientWidth;
        }
        const outerWidth =
          zoomed && element.offsetWidth
            ? element.offsetWidth - scrollbar.current
            : element.clientWidth;
        const outerHeight = (zoomed && element.offsetHeight) || element.clientHeight;
        const width =
          outerWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) || 0;
        const height =
          outerHeight - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom) || 0;
        if (width <= 0 || height <= 0) return;
        const next = pickBookStage(width, height, geometry, minFont, maxPages);
        const font = bookFontSize(width, height, geometry, next, minFont);
        const before = size.current;
        size.current = { width, font, stage: next };
        // the zoom belongs to its stage
        if (before && before.stage !== next) zoom.set(1);
        element.style.setProperty("--book-font-size", `${font * zoom.get()}px`);
        element.toggleAttribute("data-zoom", zoom.get() > 1);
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
    [geometry, maxPages, minFont, place, reveal, zoom],
  );

  const shown = position && `${stage}:${position.page}:${position.column}`;
  /** The shown part and the active word of the last rendering. */
  const before = useRef<string>(undefined);
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs when another part is shown
  useLayoutEffect(() => {
    const { position } = latest.current;
    if (!position || !strip.current || !area.current) return;
    const turn = turning.current;
    turning.current = undefined;
    const open = `${bookId}-${spreadNumber(latest.current.pages ?? [], position.page)}`;
    // within the open book the pages slide; a new spread has its own entrance
    strip.current.toggleAttribute("data-slide", !!turn && spread.current === open);
    spread.current = open;
    place();
    if (turn && zoom.get() > 1) {
      // zoomed, every turn begins at the top: of the page on its outer edge, of a column where its lines begin
      const element = area.current;
      const sheet = strip.current.parentElement;
      sheet?.removeAttribute("data-turned");
      const { stage, pages, geometry } = latest.current;
      const right = alignsRight(stage, position, geometry, spreadShift(pages ?? []));
      const font = (size.current?.font ?? 0) * zoom.get();
      let left = 0;
      const shownColumn = strip.current.children
        .item(position.page - spreadStart(position.page, spreadShift(pages ?? [])))
        ?.querySelectorAll(".book-column")[position.column];
      if (stage === "column" && shownColumn?.getAttribute("dir") === "rtl") {
        // the lines begin at the right: up to one em behind the column, or with its outer margin
        const end = (PAGE_METRICS.margin + geometry.columnWidth + 1) * font;
        left = right ? element.scrollWidth : Math.max(0, end - element.clientWidth);
      } else if (stage === "two") {
        left = Math.max(0, parseFloat(strip.current.style.getPropertyValue("--book-x")) || 0);
      } else if (right && stage === "column") {
        // one em before the column; its verse numbers stand at the other side
        const column = (geometry.columnWidth + PAGE_METRICS.margin + 1) * font;
        left = Math.max(0, (sheet?.offsetWidth ?? 0) - column);
      } else if (right) left = element.scrollWidth;
      element.scrollTop = 0;
      element.scrollLeft = left;
    } else if (turn) area.current.scrollTop = turn > 0 ? 0 : area.current.scrollHeight;
    // another text on the same zoomed page: the view stays where the reader has moved it
    else if (zoom.get() === 1 || before.current !== `${shown}:${anchor}`) reveal(true);
  }, [shown, pages]);
  useLayoutEffect(() => {
    before.current = `${shown}:${anchor}`;
  });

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

  const move = useCallback((target: BookPosition, onPage = false) => {
    const { pages, words, stage, onMove } = latest.current;
    if (!pages || !words) return;
    const { start, end } = visibleWords(pages, target, onPage && stage === "two" ? "page" : stage);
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
  useBookInput(area, step, onArrow, zoom);

  // what lies on a page before or after the laid out ones is only known after its layout: then the address follows it
  const arrived = typeof anchor !== "number" && ready;
  // biome-ignore lint/correctness/useExhaustiveDependencies: once per arrival
  useEffect(() => {
    const { pages, anchor } = latest.current;
    if (arrived && pages) {
      const exact = typeof anchor === "object" && anchor.exact;
      // a page asked for by its number begins at its top, wherever the area was scrolled to
      if (exact && area.current) area.current.scrollTop = 0;
      move(positionOf(pages, anchor), exact);
    }
  }, [arrived, pages]);

  const canTurn = (direction: -1 | 1) =>
    !!position &&
    (!!stepBook(pages as BookPageLayout[], position, stage, direction) ||
      (direction > 0 ? hasNextBook : hasPreviousBook));

  let label = "";
  let sheet: ReactNode;
  if (ready && position) {
    const first = spreadStart(position.page, spreadShift(pages));
    const current = pages[position.page] as BookPageLayout;
    const both = [pages[first], pages[first + 1]];
    const onShow = stage === "two" ? both.filter((page) => page !== undefined) : [current];
    if (stage === "two") {
      const [left, right] = onShow;
      label =
        left && right
          ? t("bible.book.spread", { from: left.number, to: right.number })
          : t("bible.book.single", { page: left?.number });
    } else {
      label = t(
        pageSide(current) === "left" ? "bible.book.positionLeft" : "bible.book.positionRight",
        { page: current.number },
      );
      if (stage === "column" && geometry.columns === 2) {
        label = t("bible.book.column", { position: label, column: position.column + 1 });
      }
    }
    // printed editions: recorded or computed, always said
    if (current.estimated !== undefined) {
      const estimated = onShow.filter((page) => page.estimated);
      if (estimated.length === 0) label = t("bible.book.recorded", { position: label });
      else if (estimated.length === onShow.length) {
        label = t("bible.book.estimated", { position: label });
      } else {
        label = t("bible.book.partlyEstimated", { position: label, page: estimated[0]?.number });
      }
    }
    const number = spreadNumber(pages, position.page);
    sheet = (
      <div key={`${bookId}-${number}`} className="book-sheet" data-turned={turned}>
        <div ref={strip} className="book-strip" data-stage={stage} data-theme={theme}>
          {both.map((page, offset) => {
            const index = first + offset;
            return (
              <div
                key={index}
                aria-hidden={stage !== "two" && index !== position.page}
                inert={stage !== "two" && index !== position.page}
              >
                <BookPage
                  page={page}
                  side={offset === 0 ? "left" : "right"}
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
      <BookPageBar
        label={label}
        canPrevious={canTurn(-1)}
        canNext={canTurn(1)}
        onTurn={step}
        zoom={zoom}
        texts={texts}
        start={barStart}
        recordHref={
          position && recordHref?.((pages as BookPageLayout[])[position.page]?.number ?? 1)
        }
      />
      {overlay}
    </div>
  );
}
