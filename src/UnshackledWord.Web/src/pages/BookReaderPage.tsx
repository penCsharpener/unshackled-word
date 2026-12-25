import {
  type MouseEvent,
  type PointerEvent,
  useCallback,
  useEffect,
  useId,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  useSyncExternalStore,
} from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useNavigate } from "react-router";
import { BookChapterPicker } from "@/components/BookChapterPicker";
import type { BookPageContent } from "@/components/BookPage";
import { BookView } from "@/components/BookView";
import { Button } from "@/components/Button";
import { HeaderSlot } from "@/components/HeaderSlot";
import { ReaderViewMenu } from "@/components/ReaderViewMenu";
import { VersionMenu } from "@/components/VersionMenu";
import { trackRevisionLevel } from "@/lib/analytics";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { ActiveVerseStore, verseOfHash } from "@/lib/bible/activeVerse";
import { useBookFont } from "@/lib/bible/bookFont";
import {
  type BookPageLayout,
  type BookWord,
  DEFAULT_BOOK_GEOMETRY,
  layoutBook,
} from "@/lib/bible/bookLayout";
import { measureBookText } from "@/lib/bible/bookMeasure";
import { adjacentChapter, bookName, chapterCount, chapterPath } from "@/lib/bible/books";
import { useBookText } from "@/lib/bible/queries";
import { READER_LAYOUTS, type StudyTool } from "@/lib/bible/readerLayout";
import { revealWord, undoReveal, wordElement } from "@/lib/bible/revealWord";
import type { BibleStructureBook, ChapterRef, WordToken } from "@/lib/bible/types";
import { useReaderLayout } from "@/lib/bible/useReaderLayout";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import { wordKey } from "@/lib/bible/words";
import { useReaderLevel } from "@/lib/revision/readerLevel";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { BookVerseNumber, BookWordButton, bookVerseKey } from "./chapter/BookWordButton";
import { ReaderDock } from "./chapter/ReaderDock";
import { StudyToolContext } from "./chapter/StudyToolContext";
import { useActiveVerse } from "./chapter/useActiveVerse";
import { useBookWords } from "./chapter/useBookWords";
import { useChapterSidePanel } from "./chapter/useChapterSidePanel";
import { useStudyViews } from "./chapter/useStudyViews";
import { useReaderStores, useWordControls } from "./chapter/useWordControls";
import { WordDetailPanel } from "./chapter/WordDetailPanel";
import { WordHoverTip } from "./chapter/WordHoverTip";

/** Position of a turned page, kept in the history entry: it survives a reload and a change of the version. */
interface BookLocationState {
  bookAt?: { chapter: number; verse: number; offset: number };
  bookEnd?: boolean;
}

/** Index of the word at a stored position; without that verse the start of the chapter. */
function findWord(words: readonly BookWord[], at: NonNullable<BookLocationState["bookAt"]>) {
  const verse = words.findIndex((w) => w.chapter === at.chapter && w.verse === at.verse);
  if (verse < 0) return words.findIndex((w) => w.chapter === at.chapter);
  let index = verse;
  while (index < verse + at.offset && words[index + 1]?.verse === at.verse) index++;
  return index;
}

const NO_TOOLS: readonly StudyTool[] = [];

/** Controls, typed text, open dialogs and menus keep their Escape. */
const escapeTaken = (event: KeyboardEvent) =>
  event.defaultPrevented ||
  (event.target instanceof Element &&
    !!event.target.closest('input:not([type="checkbox"]), textarea, select')) ||
  !!document.querySelector('dialog[open], [role="menu"]');

/**
 * The word detail lies over the book: at the side of its placement, or at the other one while it would cover the word.
 * `part` changes when the word may have moved (another page).
 */
function FlyoutSide({ words, part }: { words: WordSelectionStore; part: string }) {
  const open = useSyncExternalStore(words.subscribe, words.selected)?.key;
  // biome-ignore lint/correctness/useExhaustiveDependencies: checked again for another word or page
  useLayoutEffect(() => {
    const view = document.querySelector(".book-view");
    if (open === undefined) {
      view?.removeAttribute("data-flip");
      return;
    }
    const card = view?.querySelector(".word-flyout-card")?.getBoundingClientRect();
    const word = wordElement(open)?.getBoundingClientRect();
    if (card && word && word.right > card.left && word.left < card.right) {
      view?.toggleAttribute("data-flip");
    }
  }, [open, part]);
  return null;
}

export interface BookReaderPageProps {
  books: BibleStructureBook[];
  chapterRef: ChapterRef;
}

/** The reader in the book view: the pages of the open Bible book; the address follows the page (roadmap 0040). */
export function BookReaderPage({ books, chapterRef: ref }: BookReaderPageProps) {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();
  const auth = useAuth();
  const canRevise = hasWriteRole(auth.user);
  const signedIn = auth.status === "authenticated";
  const reader = useReaderLevel();
  const layout = useReaderLayout();
  const detailId = useId();
  const font = useBookFont();
  const text = useBookText(reader.ready ? ref.bookId : null, reader.level);
  const sorted = useMemo(() => [...books].sort((a, b) => a.id - b.id), [books]);
  const at = sorted.findIndex((b) => b.id === ref.bookId);
  const book = sorted[at] as BibleStructureBook;
  const previousBook = sorted[at - 1];
  const nextBook = sorted[at + 1];
  const geometry = DEFAULT_BOOK_GEOMETRY;

  const words = text.data;
  // the printed book is German, whatever the language of the interface
  const pages = useMemo(
    () =>
      words && font.status === "ready"
        ? layoutBook({ title: book.nameDe, words, geometry, measure: measureBookText })
        : undefined,
    [words, font.status, book.nameDe],
  );

  const state = (location.state ?? {}) as BookLocationState;
  const linked = verseOfHash(location.hash);
  let anchor: number | "end" = 0;
  if (words) {
    if (state.bookAt) anchor = findWord(words, state.bookAt);
    else if (state.bookEnd) anchor = "end";
    else if (linked !== undefined) {
      anchor = findWord(words, { chapter: ref.chapter, verse: linked, offset: 0 });
    } else anchor = words.findIndex((w) => w.chapter === ref.chapter);
    if (typeof anchor === "number") anchor = Math.max(0, anchor);
  }

  const move = useCallback(
    (index: number) => {
      const word = words?.[index];
      if (!words || !word) return;
      let offset = 0;
      while (
        words[index - offset - 1]?.chapter === word.chapter &&
        words[index - offset - 1]?.verse === word.verse
      ) {
        offset++;
      }
      const path = chapterPath({ bookId: ref.bookId, chapter: word.chapter });
      // the query of a link (`?v=`, `?note=`) holds as long as its chapter
      navigate(word.chapter === ref.chapter ? path + location.search : path, {
        replace: true,
        preventScrollReset: true,
        state: {
          bookAt: { chapter: word.chapter, verse: word.verse, offset },
        } satisfies BookLocationState,
      });
    },
    [words, ref.bookId, ref.chapter, location.search, navigate],
  );

  const leave = useCallback(
    (step: -1 | 1) => {
      if (step === 1 && nextBook) {
        navigate(chapterPath({ bookId: nextBook.id, chapter: 1 }), {
          replace: true,
          preventScrollReset: true,
        });
      } else if (step === -1 && previousBook) {
        navigate(chapterPath({ bookId: previousBook.id, chapter: chapterCount(previousBook) }), {
          replace: true,
          preventScrollReset: true,
          state: { bookEnd: true } satisfies BookLocationState,
        });
      }
    },
    [nextBook, previousBook, navigate],
  );

  const rangeOf = useCallback(
    (page: BookPageLayout) => {
      const first = words?.[page.columns[0]?.start ?? 0];
      const last = words?.[(page.columns[page.columns.length - 1]?.end ?? 1) - 1];
      if (!first || !last) return "";
      const from = `${bookName(book, i18n.language)} ${first.chapter},${first.verse}`;
      return `${from} – ${last.chapter},${last.verse}`;
    },
    [words, book, i18n.language],
  );

  const { words: selection, sheet, sheetTools } = useReaderStores();
  const activeIndex = typeof anchor === "number" ? anchor : undefined;
  const activeAt = activeIndex === undefined ? undefined : words?.[activeIndex];
  const [shown, setShown] = useState<{ start: number; end: number }>();
  const onShow = useCallback((start: number, end: number) => setShown({ start, end }), []);
  const {
    tokens,
    isError: wordsFailed,
    retry: retryWords,
  } = useBookWords({
    bookId: ref.bookId,
    level: reader.level,
    words,
    shown,
    anchor: activeIndex,
    store: selection,
  });

  /** Verses of the chapter of the address, for the study data of the active verse. */
  const chapterVerses = useMemo(
    () => [...new Set(words?.filter((w) => w.chapter === ref.chapter).map((w) => w.verse))],
    [words, ref.chapter],
  );
  const activeVerse = useActiveVerse(ref, chapterVerses, selection);
  const [marked] = useState(() => new ActiveVerseStore(0));
  // the active verse is the one of the active word, however it got there: click, turning or address
  useLayoutEffect(() => {
    if (!activeAt) return;
    marked.select(bookVerseKey(activeAt.chapter, activeAt.verse));
    activeVerse.select(activeAt.verse);
  }, [marked, activeVerse, activeAt]);

  const firstWordOf = (chapter: number, verse: number) =>
    words?.findIndex((w) => w.chapter === chapter && w.verse === verse) ?? -1;
  /** A verse or word that is brought into view or focused once its page is shown. */
  const pendingReveal = useRef<number>(undefined);
  const pendingFocus = useRef<string>(undefined);
  const touch = useRef(false);
  const showVerse = useStableCallbacks({
    show: (verse: number) => {
      const index = firstWordOf(ref.chapter, verse);
      if (index < 0) return;
      pendingReveal.current = index;
      move(index);
    },
  }).show;
  const controls = useWordControls({
    words: selection,
    sheet,
    activeVerse,
    showVerse,
    isTouch: () => touch.current,
    focusStepped: (key) => {
      pendingFocus.current = key;
    },
  });
  const { detailActions, detailTakesFocus, focusWord } = controls;
  useEffect(() => {
    const key = pendingFocus.current;
    const element = key === undefined ? null : wordElement(key);
    if (key !== undefined && element && !element.closest("[inert]")) {
      pendingFocus.current = undefined;
      focusWord(key);
      revealWord(element);
    }
    const index = pendingReveal.current;
    const verse = document.querySelector<HTMLElement>(`[data-word-index="${index}"]`);
    if (index !== undefined && verse && !verse.closest("[inert]")) {
      pendingReveal.current = undefined;
      revealWord(verse);
    }
  });

  // however a word was opened (click, step, "Zuletzt", original word): it becomes the active word, which stays visible
  const follow = useStableCallbacks({
    open: (key: string) => {
      const index = tokens.indexOf(key);
      if (index !== undefined && index !== activeIndex) move(index);
    },
  }).open;
  useEffect(() => {
    let last = selection.selected()?.key;
    return selection.subscribe(() => {
      const key = selection.selected()?.key;
      if (key !== undefined && key !== last) follow(key);
      // the page goes back to where it was before the detail covered the word
      if (key === undefined && last !== undefined) undoReveal();
      last = key;
    });
  }, [selection, follow]);
  const turn = useCallback(
    (index: number) => {
      selection.close();
      move(index);
    },
    [selection, move],
  );
  // a followed link to another chapter starts afresh; turning and choosing keep the sheet
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs for every chapter change
  useEffect(() => {
    if (state.bookAt) return;
    selection.close();
    sheet.close();
  }, [ref.bookId, ref.chapter]);
  const arrival = useRef(location.key);
  if (!state.bookAt) arrival.current = location.key;

  const side = useChapterSidePanel({
    ref,
    layout: READER_LAYOUTS[0], // the book view has no side columns yet (roadmap 0040.5f)
    noRows: true,
    level: reader.level,
    canRevise,
    colRef: useRef<HTMLDivElement>(null),
    eyeOriginalOpen: false,
    words: selection,
    activeVerse,
    sheetTools,
    showVerse,
  });
  const chapterLabel = `${bookName(book, i18n.language)} ${ref.chapter}`;
  const { renderSheetTool } = useStudyViews({
    side,
    chapter: ref,
    chapterLabel,
    level: reader.level,
    books,
    words: selection,
    activeVerse,
    signedIn,
    canRevise,
    selectOriginal: controls.selectOriginal,
    hasColumn: false,
    inlineSwitch: false,
  });

  const events = useStableCallbacks({
    click: (event: MouseEvent<HTMLElement>, word: WordToken) =>
      controls.toggleWord(wordKey(word), event),
    pointerDown: (event: PointerEvent) => {
      touch.current = event.pointerType === "touch";
      selection.hover(undefined);
    },
    hover: controls.hoverWord,
    unhover: () => selection.hover(undefined),
  });
  const { selectVerse } = useStableCallbacks({
    selectVerse: (index: number, verse: number) => {
      const first = firstWordOf(words?.[index]?.chapter ?? ref.chapter, verse);
      if (first >= 0) turn(first);
    },
  });
  const content = useMemo<BookPageContent>(
    () => ({
      renderWord: (index, text) => (
        <BookWordButton
          tokens={tokens}
          words={selection}
          events={events}
          index={index}
          text={text}
          detailId={detailId}
        />
      ),
      renderNumber: (index, verse, label) => (
        <BookVerseNumber
          active={marked}
          chapter={words?.[index]?.chapter ?? 0}
          verse={verse}
          label={label}
          index={index}
          onSelect={selectVerse}
        />
      ),
    }),
    [words, tokens, selection, events, detailId, marked, selectVerse],
  );

  const keys = useStableCallbacks({
    escape: (event: KeyboardEvent) => {
      if (!escapeTaken(event)) controls.escapeKey(event);
    },
    arrow: (step: -1 | 1) => {
      if (!selection.selected()) return false;
      detailActions.step(step);
      return true;
    },
  });
  useEffect(() => {
    window.addEventListener("keydown", keys.escape);
    return () => window.removeEventListener("keydown", keys.escape);
  }, [keys]);

  const previous = adjacentChapter(books, ref, -1);
  const next = adjacentChapter(books, ref, 1);
  const labelOf = (r: ChapterRef) => {
    const target = sorted.find((b) => b.id === r.bookId);
    return target ? `${bookName(target, i18n.language)} ${r.chapter}` : "";
  };

  const retry = (message: string, onRetry: () => void) => (
    <div role="alert" className="flex flex-wrap items-center gap-4">
      <p>{message}</p>
      <Button variant="secondary" onClick={onRetry}>
        {t("bible.retry")}
      </Button>
    </div>
  );
  const status =
    font.status === "error" ? (
      retry(t("bible.book.fontError"), font.retry)
    ) : text.isError ? (
      retry(t("bible.chapter.error"), () => void text.refetch())
    ) : words && words.length === 0 ? (
      <p className="text-fg-muted">{t("bible.chapter.empty")}</p>
    ) : (
      <p role="status" className="text-fg-muted">
        {t("bible.chapter.loading")}
      </p>
    );

  return (
    <StudyToolContext value={renderSheetTool}>
      <title>{`${bookName(book, i18n.language)} ${ref.chapter} – ${t("app.name")}`}</title>
      <BookChapterPicker
        books={books}
        currentBookId={book.id}
        currentChapter={ref.chapter}
        placement="header"
      />
      <HeaderSlot slot="version">
        <VersionMenu
          levels={reader.levels}
          value={reader.level}
          onChange={(level) => {
            reader.setLevel(level);
            trackRevisionLevel(level);
          }}
        />
        <ReaderViewMenu />
      </HeaderSlot>
      <h1 className="sr-only">{`${bookName(book, i18n.language)} ${ref.chapter}`}</h1>
      <BookView
        bookId={book.id}
        geometry={geometry}
        pages={pages}
        words={words}
        anchor={anchor}
        rangeOf={rangeOf}
        hasPreviousBook={!!previousBook}
        hasNextBook={!!nextBook}
        onMove={turn}
        onLeave={leave}
        content={content}
        arrival={arrival.current}
        onShow={onShow}
        onArrow={keys.arrow}
        overlay={
          <>
            {wordsFailed && (
              <div className="absolute inset-x-0 top-0 flex justify-center">
                {retry(t("bible.chapter.error"), retryWords)}
              </div>
            )}
            <WordDetailPanel
              id={detailId}
              store={selection}
              placement={layout.flyout}
              chapterLabel={chapterLabel}
              actions={detailActions}
              canEditMapping={false}
              noNotes
              takesFocus={detailTakesFocus}
              sheet={sheet}
              activeVerse={activeVerse}
              lxxAvailable={side.lxxAvailable}
              syntaxAvailable={side.syntaxAvailable}
            />
            <FlyoutSide words={selection} part={`${shown?.start}:${activeIndex}`} />
          </>
        }
      >
        {status}
      </BookView>
      <WordHoverTip store={selection} />
      {layout.dock && (
        <ReaderDock
          previousPath={previous ? chapterPath(previous) : undefined}
          previousLabel={previous ? labelOf(previous) : undefined}
          nextPath={next ? chapterPath(next) : undefined}
          nextLabel={next ? labelOf(next) : undefined}
          store={sheet}
          inlineTools={NO_TOOLS}
          syntaxAvailable={side.syntaxAvailable}
        />
      )}
    </StudyToolContext>
  );
}
