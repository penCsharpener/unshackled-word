import { type ReactNode, useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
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
  lastPosition,
  lineTop,
  pickBookStage,
  positionOfWord,
  spreadStart,
  stepBook,
  visibleWords,
} from "@/lib/bible/bookStage";
import { BookPage } from "./BookPage";
import { BookPageBar } from "./BookPageBar";

export interface BookViewProps {
  /** The open Bible book: a new one is a new open book, never a slide. */
  bookId: number;
  geometry: BookGeometry;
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
  pages,
  words,
  anchor,
  rangeOf,
  hasPreviousBook,
  hasNextBook,
  onMove,
  onLeave,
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
    const x = bookOffset(now.stage, position, geometry, now.width, now.font);
    strip.current.style.setProperty("--book-x", `${x}px`);
  }, []);

  /** Scrolls a page that is too high to the line of the active word, unless it is visible. */
  const reveal = useCallback(() => {
    const { pages, position, anchor } = latest.current;
    const element = area.current;
    const now = size.current;
    const sheet = strip.current?.parentElement;
    if (!pages || !position || anchor === "end" || !element || !now || !sheet) return;
    const top = sheet.offsetTop + lineTop(pages, position, anchor) * now.font;
    const bottom = top + PAGE_METRICS.lineHeight * now.font;
    if (top < element.scrollTop || bottom > element.scrollTop + element.clientHeight) {
      element.scrollTop = Math.max(0, top - element.clientHeight / 3);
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
        const next = pickBookStage(width, height, geometry);
        const font = bookFontSize(width, height, geometry, next);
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
    [geometry, place, reveal],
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
    else reveal();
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
      if (target) move(target);
      else onLeave(direction);
    },
    [move],
  );
  useBookInput(area, step);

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
              <div key={index} aria-hidden={stage !== "two" && index !== position.page}>
                <BookPage page={page} geometry={geometry} range={page ? rangeOf(page) : ""} />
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
      {/* biome-ignore lint/a11y/noNoninteractiveTabindex: see above */}
      <section ref={measure} aria-label={t("bible.book.region")} tabIndex={0} className="book-area">
        {sheet ?? <div className="m-auto">{children}</div>}
      </section>
      <BookPageBar label={label} canPrevious={canTurn(-1)} canNext={canTurn(1)} onTurn={step} />
    </div>
  );
}
