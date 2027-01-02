import {
  type MouseEvent,
  memo,
  type ReactNode,
  useCallback,
  useEffect,
  useLayoutEffect,
  useRef,
} from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { SimilarVerseList } from "@/components/SimilarVerseList";
import { type ActiveVerseStore, useIsActiveVerse } from "@/lib/bible/activeVerse";
import { useLightTheme } from "@/lib/bible/lightSurfaces";
import type { LxxForm } from "@/lib/bible/lxx";
import type { OriginalSelectHandler } from "@/lib/bible/originalMark";
import type { VerseTool } from "@/lib/bible/readerLayout";
import type { SpeakerStore } from "@/lib/bible/speakers";
import type { SyntaxHoverStore } from "@/lib/bible/syntaxHover";
import type { BibleStructureBook, SimilarVerseHit, SyntaxTarget } from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import type { SearchMarks } from "./pageMarks";
import type { ChapterStudy, VisibleVerse } from "./useVisibleStudy";
import type { TskTools } from "./VerseReferences";
import { VerseRefsCompact } from "./VerseRefsCompact";
import { VerseRefsRow } from "./VerseRefsRow";
import { VerseSide } from "./VerseSide";

/** What all rows need; one object that only changes with the settings, never with the active or a hovered verse. */
export interface VerseListContext {
  bookId: number;
  level: number;
  books?: BibleStructureBook[];
  words: WordSelectionStore;
  /** e.g. "Philipper 4" */
  chapterLabel: (chapter: number) => string;
  /** Per chapter: the tools of the cross references, with the hover of its verses. */
  tskOf: (chapter: number) => TskTools;
  /** Whether a word of the text is one of the chapter. */
  ownsWord: (chapter: number) => (key: string) => boolean;
  onHoverSimilar: (chapter: number, verse: number, hit: SimilarVerseHit | undefined) => void;
  onHoverLxxWord: (chapter: number, verse: number, lxxWordId: number | undefined) => void;
  selectOriginal: OriginalSelectHandler;
  speakers: SpeakerStore;
  searchMarks: ReadonlyMap<number, SearchMarks>;
  edition: string | null;
  lxxForm: LxxForm;
  /** The German words of a verse; set = they stand in place of the original ones (the original text is on the pages). */
  germanOf?: (chapter: number, verse: number) => ReactNode;
  syntaxStore: SyntaxHoverStore;
  onSyntaxNavigate: (target: SyntaxTarget) => void;
}

interface RowProps {
  tool: VerseTool;
  rowKey: number;
  chapter: number;
  verse: number;
  study: ChapterStudy;
  context: VerseListContext;
  /** stable */
  onSelect: (key: number) => void;
}

const NO_IDS: ReadonlySet<number> = new Set();

/** The content of one verse for the tool, from the components of the running text. */
const RowContent = memo(function RowContent({
  tool,
  rowKey,
  chapter,
  verse,
  study,
  context,
  onSelect,
  current,
}: RowProps & { current: boolean }) {
  const { bookId, books } = context;
  const german = tool === "original" ? context.germanOf?.(chapter, verse) : undefined;
  if (german === undefined && !study.ready.has(tool)) return null;
  if (tool === "tsk") {
    return (
      <VerseRefsRow
        verse={verse}
        bookId={bookId}
        chapter={chapter}
        level={context.level}
        books={books}
        words={context.words}
        referencesByVerse={study.references}
        tsk={context.tskOf(chapter)}
        owns={context.ownsWord(chapter)}
      />
    );
  }
  if (tool === "similar") {
    // full texts for the active verse only, as in a side column of the running text
    return current ? (
      <SimilarVerseList
        source={
          study.similar.get(verse) ?? {
            hebRefId: 0,
            bibleBookId: bookId,
            chapter,
            verse,
            hits: [],
          }
        }
        books={books}
        onHoverHit={(hit) => context.onHoverSimilar(chapter, verse, hit)}
      />
    ) : (
      <VerseRefsCompact
        tool="similar"
        verse={verse}
        books={books}
        tsk={context.tskOf(chapter)}
        similar={study.similar.get(verse)}
        onOpen={() => onSelect(rowKey)}
      />
    );
  }
  return (
    <VerseSide
      mode={tool}
      verse={verse}
      bookId={bookId}
      chapter={chapter}
      reference={`${context.chapterLabel(chapter)},${verse}`}
      books={books}
      words={context.words}
      original={study.originals.get(verse)}
      language={study.language}
      lexicon={study.lexicon}
      onSelectOriginal={context.selectOriginal}
      speakers={context.speakers}
      searchIds={context.searchMarks.get(chapter)?.original.get(verse) ?? NO_IDS}
      edition={context.edition}
      german={german}
      syntax={study.syntax.get(verse)}
      syntaxStore={context.syntaxStore}
      onSyntaxNavigate={context.onSyntaxNavigate}
      lxx={study.lxx.get(verse)}
      lxxForm={context.lxxForm}
      onHoverLxxWord={(of, id) => context.onHoverLxxWord(chapter, of, id)}
    />
  );
});

/** The buttons in a row that also choose its verse: its number and the words. Every other control keeps its own job. */
const CHOOSING = "[data-row-number], [data-original-word-id], [data-syntax-word-id]";

/** One verse of the list; it subscribes to its own state, so choosing a verse re-renders two rows. */
const VerseListRow = memo(function VerseListRow({
  active,
  ...props
}: RowProps & { active: ActiveVerseStore }) {
  const { tool, rowKey, chapter, verse, context, onSelect } = props;
  const current = useIsActiveVerse(active, rowKey);
  const hebrew =
    context.bookId < 40 && ((tool === "original" && !context.germanOf) || tool === "syntax");
  const choose = (event: MouseEvent<HTMLLIElement>) => {
    const target = event.target as Element;
    // cards and editors are portals or dialogs of their own
    if (!event.currentTarget.contains(target)) return;
    if (target.closest('a, input, select, textarea, label, [role="dialog"], dialog')) return;
    const button = target.closest("button");
    if (button && !button.matches(CHOOSING)) return;
    onSelect(rowKey);
  };
  return (
    // biome-ignore lint/a11y/useKeyWithClickEvents: the number of the row is the button for the keyboard
    <li
      data-row={rowKey}
      aria-current={current ? "true" : undefined}
      onClick={choose}
      className={`book-row flex items-start gap-2 ${hebrew ? "flex-row-reverse" : ""}`}
    >
      <Button
        variant="inline"
        data-row-number={rowKey}
        aria-label={`${context.chapterLabel(chapter)},${verse}`}
        className="w-10 shrink-0 py-1 font-sans text-xs font-semibold text-fg-muted"
      >
        {`${chapter},${verse}`}
      </Button>
      <div className="min-w-0 flex-1">
        {/* only the similar verses differ for the active one */}
        <RowContent {...props} current={tool === "similar" && current} />
      </div>
    </li>
  );
});

export interface VerseListPaneProps {
  tool: VerseTool;
  /** The verses of the visible pages or column; the same array while they stay. */
  verses: readonly VisibleVerse[];
  studies: ReadonlyMap<number, ChapterStudy>;
  /** The active verse of the book (`bookVerseKey`). */
  active: ActiveVerseStore;
  context: VerseListContext;
  /** A verse is chosen in the list; stable. */
  onSelect: (key: number) => void;
}

/**
 * The verses of the visible part of the book with the content of one study tool, in a scroll area of its own that follows
 * the active verse (roadmap 0040). It knows neither side nor window width.
 */
export const VerseListPane = memo(function VerseListPane({
  tool,
  verses,
  studies,
  active,
  context,
  onSelect,
}: VerseListPaneProps) {
  const { t } = useTranslation();
  const theme = useLightTheme(tool);
  const box = useRef<HTMLDivElement>(null);
  /** Scrolls to the active verse; `top`: also when it is visible. */
  const reveal = useCallback(
    (top: boolean) => {
      const element = box.current;
      const row = element?.querySelector<HTMLElement>(`[data-row="${active.verse()}"]`);
      if (!element || !row) return;
      const from = row.offsetTop;
      // a verse higher than the list is visible while its start is
      const end = from + Math.min(row.offsetHeight, element.clientHeight);
      if (top || from < element.scrollTop || end > element.scrollTop + element.clientHeight) {
        element.scrollTop = from;
      }
    },
    [active],
  );
  // after the rows have rendered: the active one can be higher than before
  useEffect(() => {
    let frame = 0;
    const unsubscribe = active.subscribe(() => {
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(() => reveal(false));
    });
    return () => {
      cancelAnimationFrame(frame);
      unsubscribe();
    };
  }, [active, reveal]);
  // other verses (a turned page) or another tool: the list starts at the active verse, the first new one after turning
  const shown = `${tool}:${verses[0]?.key}:${verses[verses.length - 1]?.key}`;
  // biome-ignore lint/correctness/useExhaustiveDependencies: once per shown part
  useLayoutEffect(() => {
    if (box.current) box.current.scrollTop = 0;
    reveal(true);
  }, [shown, reveal]);
  // arriving data moves the rows
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs for new data
  useLayoutEffect(() => reveal(false), [studies, reveal]);
  return (
    <div ref={box} data-theme={theme} className="book-list reader-pane-scroll">
      <ol aria-label={t("bible.book.verses")} className="flex flex-col gap-1">
        {verses.map((v) => {
          const study = studies.get(v.chapter);
          return (
            study && (
              <VerseListRow
                key={v.key}
                rowKey={v.key}
                chapter={v.chapter}
                verse={v.verse}
                tool={tool}
                study={study}
                context={context}
                active={active}
                onSelect={onSelect}
              />
            )
          );
        })}
      </ol>
    </div>
  );
});
