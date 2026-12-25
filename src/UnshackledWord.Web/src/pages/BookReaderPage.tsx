import { type UseQueryResult, useQueries } from "@tanstack/react-query";
import {
  type MouseEvent,
  type PointerEvent,
  type ReactNode,
  useCallback,
  useEffect,
  useId,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useNavigate } from "react-router";
import { BookChapterPicker } from "@/components/BookChapterPicker";
import type { BookPageContent } from "@/components/BookPage";
import { BookView } from "@/components/BookView";
import { Button } from "@/components/Button";
import { HeaderSlot } from "@/components/HeaderSlot";
import { NotesOverlay, noteTarget } from "@/components/NotesOverlay";
import { ReaderViewMenu } from "@/components/ReaderViewMenu";
import { SearchMarkBar } from "@/components/SearchMarkBar";
import { Tabs } from "@/components/Tabs";
import { VersionMenu } from "@/components/VersionMenu";
import { trackRevisionLevel } from "@/lib/analytics";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { ActiveVerseStore, verseOfHash } from "@/lib/bible/activeVerse";
import { useBookFont } from "@/lib/bible/bookFont";
import { type BookPageLayout, type BookWord, layoutBook } from "@/lib/bible/bookLayout";
import { measureBookText } from "@/lib/bible/bookMeasure";
import { useBookGeometry, useBookStageSettings } from "@/lib/bible/bookSettings";
import { adjacentChapter, bookName, chapterCount, chapterPath } from "@/lib/bible/books";
import { lxxHebrewWordIds } from "@/lib/bible/lxx";
import { useBookText } from "@/lib/bible/queries";
import { isPaneTool, type ReaderSide, type StudyTool } from "@/lib/bible/readerLayout";
import { setReaderView } from "@/lib/bible/readerView";
import { revealWord, undoReveal, wordElement } from "@/lib/bible/revealWord";
import type {
  BibleStructureBook,
  ChapterRef,
  CrossReference,
  SimilarVerseHit,
  SyntaxTarget,
  WordToken,
} from "@/lib/bible/types";
import { useReaderLayout } from "@/lib/bible/useReaderLayout";
import { parseVerseSelection } from "@/lib/bible/verseSelection";
import { wordKey } from "@/lib/bible/words";
import type { Note, NoteTarget } from "@/lib/notes/api";
import { chapterNotesQuery } from "@/lib/notes/queries";
import type { WordPoint } from "@/lib/notes/selection";
import { useShowOthersNotes } from "@/lib/notes/showOthers";
import { useReadingTracking } from "@/lib/reading/settings";
import { useRangePaint } from "@/lib/reading/useRangePaint";
import { useReaderLevel } from "@/lib/revision/readerLevel";
import { useAfterPaint } from "@/lib/useAfterPaint";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { BookVerseNumber, BookWordButton } from "./chapter/BookWordButton";
import { BookMarkStore, type BookNoteEntry, BookNoteMarkers } from "./chapter/bookMarks";
import { BookChapterReading, BookReadingStore, bookVerseKey } from "./chapter/bookReading";
import { ChapterMenu } from "./chapter/ChapterMenu";
import { ColumnToggles } from "./chapter/ColumnToggles";
import { type EditorRequest, requestEditor } from "./chapter/editorHandoff";
import { hasPosition } from "./chapter/pageMarks";
import { ReaderDock } from "./chapter/ReaderDock";
import { ReanchorNotice } from "./chapter/ReanchorNotice";
import { StudyToolContext } from "./chapter/StudyToolContext";
import { StudyToolHead } from "./chapter/StudyToolHead";
import { SyntaxFooter } from "./chapter/SyntaxFooter";
import { useActiveVerse } from "./chapter/useActiveVerse";
import { selectedTarget, useBookMarks } from "./chapter/useBookMarks";
import { useBookWords } from "./chapter/useBookWords";
import {
  useChapterSidePanel,
  type WordPositions,
  wordLinkPositions,
} from "./chapter/useChapterSidePanel";
import { useNoteSelection } from "./chapter/useNoteSelection";
import { useNoteLink, useReaderNotes } from "./chapter/useReaderNotes";
import { useSearchMarks } from "./chapter/useSearchMarks";
import { useStudyViews } from "./chapter/useStudyViews";
import { useVisibleStudy, type VisibleVerse } from "./chapter/useVisibleStudy";
import { useReaderStores, useWordControls } from "./chapter/useWordControls";
import { type VerseListContext, VerseListPane } from "./chapter/VerseListPane";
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
const NO_NUMBERS: readonly number[] = [];
const NO_NOTE_LIST: Note[] = [];
const chapterOfKey = (key: number) => Math.floor(key / 1000);
const notesByChapter = (results: UseQueryResult<Note[]>[]) => ({
  data: results.map((r) => r.data),
  status: results.map((r) => r.status),
  retry: (at: number) => void results[at]?.refetch(),
});
/** The `location.key` of the last editor link that switched to the running text. */
let editorLink: string | undefined;

/** Controls, typed text, open dialogs and menus keep their Escape. */
const escapeTaken = (event: KeyboardEvent) =>
  event.defaultPrevented ||
  (event.target instanceof Element &&
    !!event.target.closest('input:not([type="checkbox"]), textarea, select')) ||
  !!document.querySelector('dialog[open], [role="menu"]');

/** A side panel: the tools as tabs, the options of the chosen one and the verses on screen. */
function BookPanel({
  side,
  tools,
  active,
  onChange,
  children,
}: {
  side: ReaderSide;
  tools: readonly StudyTool[];
  active: StudyTool;
  onChange: (tool: StudyTool) => void;
  children: ReactNode;
}) {
  const { t } = useTranslation();
  const right = side === "right";
  return (
    <aside
      aria-label={t(right ? "bible.sidePanel.railRight" : "bible.sidePanel.rail")}
      data-side={side}
      className="book-panel font-sans"
    >
      <Tabs
        idPrefix={`reader-${side}`}
        label={t(right ? "bible.sidePanel.modeGroupRight" : "bible.sidePanel.modeGroup")}
        tabs={tools.map((tool) => ({ key: tool, label: t(`bible.sidePanel.tab.${tool}`) }))}
        active={active}
        onChange={(key) => onChange(key as StudyTool)}
      >
        {children}
      </Tabs>
    </aside>
  );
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
  const { tracking, setTracking } = useReadingTracking();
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
  const geometry = useBookGeometry();
  const { maxPages, minFont } = useBookStageSettings();

  const words = text.data;
  // the printed book is German, whatever the language of the interface
  const pages = useMemo(
    () =>
      words && font.status === "ready"
        ? layoutBook({ title: book.nameDe, words, geometry, measure: measureBookText })
        : undefined,
    [words, font.status, book.nameDe, geometry],
  );

  const state = (location.state ?? {}) as BookLocationState;
  // `?v=1-5,7` (deep link from a reference) marks those verses; without a hash the first one is opened
  const passageVerses = useMemo(
    () => parseVerseSelection(new URLSearchParams(location.search).get("v")),
    [location.search],
  );
  const linked =
    verseOfHash(location.hash) ?? (passageVerses.size > 0 ? Math.min(...passageVerses) : undefined);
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
  // panels, word data and marks follow the turned page: it is painted first
  const onShow = useAfterPaint(
    useCallback((start: number, end: number) => setShown({ start, end }), []),
  );
  const noteSelection = useNoteSelection(
    selection,
    // a selection stays within its chapter
    (from, to) => chapterOfKey(from.verse) === chapterOfKey(to.verse),
  );
  const {
    tokens,
    chapters,
    versesOf,
    starts,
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

  /** The chapter the notes overlay and new notes belong to. */
  const [chosenChapter, setChosenChapter] = useState(ref.chapter);
  const selectionChapter = noteSelection.selection
    ? chapterOfKey(noteSelection.selection.anchor.verse)
    : undefined;
  const noteChapter = selectionChapter ?? chosenChapter;
  const { showOthers, setShowOthers } = useShowOthersNotes();
  const noteChapters = useMemo(
    () => [...new Set([...chapters, noteChapter, ref.chapter])].sort((a, b) => a - b),
    [chapters, noteChapter, ref.chapter],
  );
  const noteQueries = useQueries({
    queries: noteChapters.map((chapter) => ({
      ...chapterNotesQuery(
        { bookId: ref.bookId, chapter },
        reader.level,
        showOthers,
        auth.user?.userId,
      ),
      enabled: auth.status !== "loading",
    })),
    combine: notesByChapter,
  });
  const notesAt = noteChapters.indexOf(noteChapter);
  const noteActions = useReaderNotes({
    chapter: { bookId: ref.bookId, chapter: noteChapter },
    notes: noteQueries.data[notesAt],
    clearSelection: () => noteSelection.setSelection(undefined),
  });
  useNoteLink(ref, noteQueries.data[noteChapters.indexOf(ref.chapter)], (id) => {
    const note = noteQueries.data[noteChapters.indexOf(ref.chapter)]?.find((n) => n.id === id);
    setChosenChapter(ref.chapter);
    noteActions.openNote(id, note && noteTarget(note));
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
    isTouch: noteSelection.isTouch,
    focusStepped: (key) => {
      pendingFocus.current = key;
    },
    note: (verse) => {
      setChosenChapter(openWordChapter());
      noteActions.startVerseNote(verse, false);
    },
    editMapping: (word) => {
      const index = tokens.indexOf(word.key);
      openInFlow("map", words?.[index ?? -1]?.chapter ?? ref.chapter, word.verse);
    },
  });
  /** The chapter of the open word; without one that of the address, whose active verse the study sheet shows. */
  function openWordChapter() {
    const key = selection.selected()?.key;
    const index = key === undefined ? undefined : tokens.indexOf(key);
    return words?.[index ?? -1]?.chapter ?? ref.chapter;
  }

  // editors belong to the running text: it opens them at the same verse
  const [leaving, setLeaving] = useState<{ chapter: number; verse: number }>();
  function openInFlow(kind: EditorRequest["kind"], chapter: number, verse: number) {
    requestEditor({ bookId: ref.bookId, chapter, verse, kind });
    selection.close();
    sheet.close();
    setLeaving({ chapter, verse });
    navigate(`${chapterPath({ bookId: ref.bookId, chapter })}#v${verse}`, {
      replace: true,
      preventScrollReset: true,
    });
  }
  useEffect(() => {
    if (leaving && leaving.chapter === ref.chapter && location.hash === `#v${leaving.verse}`) {
      setReaderView("flow");
    }
  }, [leaving, ref.chapter, location.hash]);
  // links that open an editor (`?map=`, `?revise=`), once per link: choosing the book again stays
  useEffect(() => {
    const query = new URLSearchParams(location.search);
    if (!(query.has("map") || query.has("revise")) || editorLink === location.key) return;
    editorLink = location.key;
    setReaderView("flow");
  }, [location.search, location.key]);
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
  const clearNoteSelection = noteSelection.setSelection;
  const turn = useCallback(
    (index: number) => {
      selection.close();
      clearNoteSelection(undefined);
      move(index);
    },
    [selection, move, clearNoteSelection],
  );
  // a followed link to another chapter starts afresh; turning and choosing keep the sheet
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs for every chapter change
  useEffect(() => {
    if (state.bookAt) return;
    selection.close();
    sheet.close();
    setChosenChapter(ref.chapter);
    noteActions.reset();
    noteSelection.reset();
  }, [ref.bookId, ref.chapter]);
  const arrival = useRef(location.key);
  if (!state.bookAt) arrival.current = location.key;

  /** The book and its panels: where the German words of the syntax roles are looked for. */
  const layoutRef = useRef<HTMLDivElement>(null);
  const side = useChapterSidePanel({
    ref,
    layout,
    noRows: true,
    level: reader.level,
    canRevise,
    colRef: layoutRef,
    eyeOriginalOpen: false,
    words: selection,
    activeVerse,
    sheetTools,
    showVerse,
  });
  const leftMode = side.sideMode === "off" ? undefined : side.sideMode;
  const { rightMode } = side;
  // the word detail covers a panel; while that one is hidden it opens as the bottom sheet
  const placement =
    (layout.flyout === "over-left" && !leftMode) || (layout.flyout === "over-right" && !rightMode)
      ? "sheet"
      : layout.flyout;
  const chapterLabel = `${bookName(book, i18n.language)} ${ref.chapter}`;
  const { tskTools, renderSheetTool } = useStudyViews({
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
    onNote: detailActions.note,
    hasColumn: false,
    inlineSwitch: false,
  });

  const search = useSearchMarks(books, ref, reader.level, chapters);
  const [marks] = useState(() => new BookMarkStore());

  /** The verses of which words are on screen, for the panels; the same array while the shown part stays. */
  const visible = useMemo(() => {
    const list: VisibleVerse[] = [];
    for (let i = shown?.start ?? 0; i < (shown?.end ?? 0); i++) {
      const word = words?.[i];
      if (!word) continue;
      const key = bookVerseKey(word.chapter, word.verse);
      if (list[list.length - 1]?.key !== key) {
        list.push({ key, chapter: word.chapter, verse: word.verse });
      }
    }
    return list;
  }, [words, shown?.start, shown?.end]);
  const visibleChapters = useMemo(() => [...new Set(visible.map((v) => v.chapter))], [visible]);
  const study = useVisibleStudy({
    bookId: ref.bookId,
    chapters: visibleChapters,
    level: reader.level,
    tools: [...(leftMode ? [leftMode] : []), ...(rightMode ? [rightMode] : []), ...sheetTools],
    showOriginal: leftMode === "original",
    tskCurate: side.tskCurate,
    onlyHighlighted: side.onlyHighlighted,
    words: selection,
    syntaxStore: side.syntaxStore,
  });

  // a hovered reference or similar verse of a panel marks its words on the page
  const hoverWords = (chapter: number, verse: number, positions: WordPositions | undefined) => {
    const start = starts.get(`${chapter}:${verse}`);
    const found = new Set<number>();
    if (positions && start !== undefined) {
      versesOf
        .get(chapter)
        ?.find((v) => v.verse === verse)
        ?.words.forEach((word, offset) => {
          if (hasPosition(positions, word)) found.add(start + offset);
        });
    }
    marks.hover(found);
  };
  const panel = useStableCallbacks({
    hoverReference: (chapter: number, verse: number, reference: CrossReference | undefined) => {
      const link = reference?.word;
      hoverWords(chapter, verse, link?.state === "ok" ? wordLinkPositions(link) : undefined);
    },
    hoverSimilar: (chapter: number, verse: number, hit: SimilarVerseHit | undefined) =>
      hoverWords(
        chapter,
        verse,
        hit?.sourcePositions && { shown: new Set(), base: new Set(hit.sourcePositions) },
      ),
    hoverLxxWord: (chapter: number, verse: number, id: number | undefined) =>
      selection.hoverOriginals(
        id === undefined ? [] : lxxHebrewWordIds(study.studies.get(chapter)?.lxx.get(verse), id),
      ),
    navigateSyntax: (target: SyntaxTarget) => side.onSyntaxNavigate(target),
    /** A verse chosen in a panel: marked on the page, which stays where the verse already is. */
    select: (key: number) => {
      const open = selection.selected()?.key;
      const at = open === undefined ? undefined : words?.[tokens.indexOf(open) ?? -1];
      // the click was on a word of the verse: it is the active one already
      if (at && bookVerseKey(at.chapter, at.verse) === key) return;
      const first = starts.get(`${Math.floor(key / 1000)}:${key % 1000}`);
      if (first === undefined) return;
      // a verse that began on the page before stays on this one
      turn(Math.max(first, shown?.start ?? 0));
      marked.reveal();
    },
  });
  // what was hovered is gone with its page
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs for every other part shown
  useEffect(() => marks.hover(), [marks, visible]);

  /** A word of the laid out book as a point of the note selection: its verse as `bookVerseKey`. */
  const pointOf = (index: number): WordPoint | undefined => {
    const word = words?.[index];
    if (!word) return undefined;
    const key = `${word.chapter}:${word.verse}`;
    return {
      verse: bookVerseKey(word.chapter, word.verse),
      index: index - (starts.get(key) ?? index),
    };
  };
  const events = useStableCallbacks({
    click: (event: MouseEvent<HTMLElement>, word: WordToken, index: number) => {
      const point = pointOf(index);
      if (!point || noteSelection.isSuppressed(point)) return;
      if (noteSelection.clickSelect(event, point, noteActions.reanchor !== undefined)) return;
      controls.toggleWord(wordKey(word), event);
    },
    pointerDown: (event: PointerEvent, index: number) => {
      selection.hover(undefined);
      const point = pointOf(index);
      if (point) noteSelection.pointerDown(event, point);
    },
    pointerMove: noteSelection.pointerMove,
    pointerEnter: (event: PointerEvent, index: number) => {
      const point = pointOf(index);
      if (point) noteSelection.pointerEnter(event, point);
    },
    contextMenu: noteSelection.contextMenu,
    hover: controls.hoverWord,
    unhover: () => selection.hover(undefined),
  });
  const { selectVerse, openNote, actOnSelection, cancelSelection } = useStableCallbacks({
    selectVerse: (index: number, verse: number) => {
      const first = firstWordOf(words?.[index]?.chapter ?? ref.chapter, verse);
      if (first < 0) return;
      turn(first);
      // also the verse that is already active: the panels scroll to it
      marked.reveal();
    },
    openNote: (entry: BookNoteEntry) => {
      setChosenChapter(entry.chapter);
      noteActions.openNote(entry.noteId, entry.passage);
    },
    actOnSelection: (target: NoteTarget) => {
      setChosenChapter(noteChapter);
      noteActions.actOnSelection(target);
    },
    cancelSelection: () => noteSelection.setSelection(undefined),
  });
  useBookMarks({
    marks,
    starts,
    tokens,
    versesOf,
    chapter: ref.chapter,
    passageVerses,
    searchMarks: search.byChapter,
    pillWords: side.pillWords,
    linkedWords: study.linkedWords,
    noteChapters,
    notes: noteQueries.data,
    chapterName: (chapter) => `${bookName(book, i18n.language)} ${chapter}`,
    selection: noteSelection.selection,
    reanchoring: noteActions.reanchor !== undefined,
    onAct: actOnSelection,
    onCancel: cancelSelection,
  });

  // reading progress of the chapters on screen; the margin numbers tick their verses
  const [readingStore] = useState(() => new BookReadingStore());
  const tracked = signedIn && tracking;
  const chapterNumbers = useMemo(() => {
    const map = new Map<number, number[]>();
    for (const word of words ?? []) {
      const list = map.get(word.chapter);
      if (!list) map.set(word.chapter, [word.verse]);
      else if (list[list.length - 1] !== word.verse) list.push(word.verse);
    }
    return map;
  }, [words]);
  const verseKeys = useMemo(
    () => chapters.flatMap((c) => (chapterNumbers.get(c) ?? []).map((v) => bookVerseKey(c, v))),
    [chapters, chapterNumbers],
  );
  const paint = useRangePaint(tracked ? readingStore : undefined, verseKeys, "data-verse-key");

  // one translator for all words: a subscription per word made turning slow
  const wordLabel = useMemo(() => {
    const labels = new Map<string, string>();
    return (word: string) => {
      let label = labels.get(word);
      if (label === undefined) {
        label = t("bible.wordDetail.trigger", { word });
        labels.set(word, label);
      }
      return label;
    };
  }, [t]);
  const content = useMemo<BookPageContent>(
    () => ({
      renderWord: (index, text) => (
        <BookWordButton
          tokens={tokens}
          words={selection}
          marks={marks}
          events={events}
          index={index}
          text={text}
          detailId={detailId}
          label={wordLabel}
        />
      ),
      renderNumber: (index, verse, label) => (
        <BookVerseNumber
          active={marked}
          reading={readingStore}
          chapter={words?.[index]?.chapter ?? 0}
          verse={verse}
          label={label}
          index={index}
          onSelect={selectVerse}
        />
      ),
      renderMargin: (from, to) => (
        <BookNoteMarkers marks={marks} from={from} to={to} onOpen={openNote} />
      ),
    }),
    [
      words,
      tokens,
      selection,
      marks,
      events,
      detailId,
      wordLabel,
      marked,
      readingStore,
      selectVerse,
      openNote,
    ],
  );

  const keys = useStableCallbacks({
    escape: (event: KeyboardEvent) => {
      if (escapeTaken(event)) return;
      if (controls.escapeKey(event)) return;
      if (event.key === "Escape") {
        if (noteSelection.selection) noteSelection.setSelection(undefined);
        else if (noteActions.reanchor) noteActions.setReanchor(undefined);
        return;
      }
      // N: notes of the selected words, else of the chapter
      if (event.key !== "n" || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) {
        return;
      }
      event.preventDefault();
      const target =
        noteSelection.selection &&
        selectedTarget(noteSelection.selection, versesOf.get(noteChapter) ?? [])?.target;
      setChosenChapter(target ? noteChapter : ref.chapter);
      noteActions.setRequest(
        target ? { passage: target } : { passage: { kind: "chapter" }, filter: "chapter" },
      );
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

  const menu = useStableCallbacks({
    note: () => {
      setChosenChapter(ref.chapter);
      noteActions.setRequest({ passage: { kind: "chapter" }, write: true, filter: "chapter" });
    },
    aiRedo: () => openInFlow("ai", ref.chapter, activeVerse.verse()),
    revise: () => openInFlow("revise", ref.chapter, activeVerse.verse()),
  });
  const chapterTracking = useMemo(
    () => (signedIn ? { value: tracking, onChange: setTracking } : undefined),
    [signedIn, tracking, setTracking],
  );

  const chapterName = useCallback(
    (chapter: number) => `${bookName(book, i18n.language)} ${chapter}`,
    [book, i18n.language],
  );
  const listContext = useMemo<VerseListContext>(() => {
    const byChapter = <T,>(make: (chapter: number) => T) => {
      const made = new Map<number, T>();
      return (chapter: number) => {
        let value = made.get(chapter);
        if (value === undefined) {
          value = make(chapter);
          made.set(chapter, value);
        }
        return value;
      };
    };
    return {
      bookId: ref.bookId,
      level: reader.level,
      books,
      words: selection,
      chapterLabel: chapterName,
      tskOf: byChapter((chapter) => ({
        ...tskTools,
        onHoverReference: (verse, reference) => panel.hoverReference(chapter, verse, reference),
      })),
      ownsWord: byChapter((chapter) => (key: string) => {
        const index = tokens.indexOf(key);
        return index !== undefined && words?.[index]?.chapter === chapter;
      }),
      onHoverSimilar: panel.hoverSimilar,
      onHoverLxxWord: panel.hoverLxxWord,
      selectOriginal: controls.selectOriginal,
      searchMarks: search.byChapter,
      edition: side.greekEdition,
      lxxForm: side.lxxForm,
      syntaxStore: side.syntaxStore,
      onSyntaxNavigate: panel.navigateSyntax,
    };
  }, [
    ref.bookId,
    reader.level,
    books,
    selection,
    chapterName,
    tskTools,
    panel,
    tokens,
    words,
    controls.selectOriginal,
    search.byChapter,
    side.greekEdition,
    side.lxxForm,
    side.syntaxStore,
  ]);
  const panelSide = { ...side, statusOf: study.statusOf, retry: study.retry };
  const panelOf = (at: ReaderSide, tool: StudyTool) => (
    <BookPanel
      side={at}
      tools={at === "left" ? side.leftTools : layout.right}
      active={tool}
      onChange={(next) => {
        if (at === "left") side.changeSideMode(next);
        else if (isPaneTool(next)) side.setRightTool(next);
      }}
    >
      <StudyToolHead
        tool={tool}
        variant="column"
        side={panelSide}
        bookId={ref.bookId}
        signedIn={signedIn}
        canRevise={canRevise}
      />
      <VerseListPane
        tool={tool}
        verses={visible}
        studies={study.studies}
        active={marked}
        context={listContext}
        onSelect={panel.select}
      />
      {tool === "syntax" && side.syntax.data && (
        <SyntaxFooter language={side.syntax.data.language} />
      )}
    </BookPanel>
  );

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
        <ChapterMenu
          onNote={menu.note}
          tracking={chapterTracking}
          onAiRedo={canRevise ? menu.aiRedo : undefined}
          onRevise={canRevise ? menu.revise : undefined}
        />
      </HeaderSlot>
      <ColumnToggles
        layout={layout}
        leftShown={leftMode !== undefined}
        rightShown={rightMode !== undefined}
        onToggle={side.toggleColumn}
      />
      <h1 className="sr-only">{`${bookName(book, i18n.language)} ${ref.chapter}`}</h1>
      <div ref={layoutRef} className="book-layout" data-columns={side.columns}>
        {leftMode && panelOf("left", leftMode)}
        <BookView
          bookId={book.id}
          geometry={geometry}
          maxPages={maxPages}
          minFont={minFont}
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
          areaProps={paint}
          strip={
            search.bar || noteActions.reanchor ? (
              <>
                {search.bar && <SearchMarkBar {...search.bar} />}
                <ReanchorNotice
                  notes={noteActions}
                  chapterLabel={`${bookName(book, i18n.language)} ${chosenChapter}`}
                />
              </>
            ) : undefined
          }
          overlay={
            wordsFailed && (
              <div className="absolute inset-x-0 top-0 flex justify-center">
                {retry(t("bible.chapter.error"), retryWords)}
              </div>
            )
          }
        >
          {status}
        </BookView>
        {rightMode && panelOf("right", rightMode)}
        <WordDetailPanel
          id={detailId}
          store={selection}
          placement={placement}
          chapterLabel={chapterLabel}
          actions={detailActions}
          canEditMapping={signedIn}
          takesFocus={detailTakesFocus}
          sheet={sheet}
          activeVerse={activeVerse}
          lxxAvailable={side.lxxAvailable}
          syntaxAvailable={side.syntaxAvailable}
        />
      </div>
      <WordHoverTip store={selection} />
      {tracked &&
        chapters.map((chapter) => (
          <BookChapterReading
            key={chapter}
            bookId={ref.bookId}
            chapter={chapter}
            verses={chapterNumbers.get(chapter) ?? NO_NUMBERS}
            store={readingStore}
          />
        ))}
      <NotesOverlay
        request={noteActions.request}
        onClose={() => noteActions.setRequest(undefined)}
        bookId={ref.bookId}
        chapter={noteChapter}
        chapterLabel={`${bookName(book, i18n.language)} ${noteChapter}`}
        verses={versesOf.get(noteChapter)}
        notes={noteQueries.data[notesAt] ?? NO_NOTE_LIST}
        status={noteQueries.status[notesAt] ?? "pending"}
        onRetry={() => noteQueries.retry(notesAt)}
        signedIn={signedIn}
        showOthers={showOthers}
        onShowOthersChange={setShowOthers}
        onReanchor={signedIn ? noteActions.startReanchor : undefined}
      />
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
