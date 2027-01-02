import { type UseQueryResult, useQueries } from "@tanstack/react-query";
import {
  Fragment,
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
import { type BookPlace, BookView } from "@/components/BookView";
import { Button } from "@/components/Button";
import { HeaderSlot } from "@/components/HeaderSlot";
import { NotesOverlay, noteTarget } from "@/components/NotesOverlay";
import { ReaderViewMenu } from "@/components/ReaderViewMenu";
import { SearchMarkBar } from "@/components/SearchMarkBar";
import { SpeakerLegend } from "@/components/SpeakerLegend";
import { Tabs } from "@/components/Tabs";
import { VersionMenu } from "@/components/VersionMenu";
import { trackRevisionLevel } from "@/lib/analytics";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { ActiveVerseStore, verseOfHash } from "@/lib/bible/activeVerse";
import type { BookLineItem, BookPageLayout, BookWord } from "@/lib/bible/bookLayout";
import {
  bookTextsOf,
  nextBookText,
  setBookEdition,
  shownBookText,
  useBookStageSettings,
  useBookTextChoice,
} from "@/lib/bible/bookSettings";
import { adjacentChapter, bookName, chapterCount, chapterPath } from "@/lib/bible/books";
import { chapterId } from "@/lib/bible/chapterRanges";
import { LightSurfacesContext } from "@/lib/bible/lightSurfaces";
import { lxxHebrewWordIds } from "@/lib/bible/lxx";
import { type OpenOriginal, OriginalCardStore } from "@/lib/bible/originalCard";
import { isPaneTool, type ReaderSide, type StudyTool } from "@/lib/bible/readerLayout";
import { setReaderView } from "@/lib/bible/readerView";
import {
  chooseWordElement,
  pointWordElement,
  revealWord,
  undoReveal,
  wordElement,
} from "@/lib/bible/revealWord";
import { useSpeakerSetting } from "@/lib/bible/speakerSetting";
import { SpeakerStore } from "@/lib/bible/speakers";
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
import { useActiveColorLayer } from "@/lib/colorLayers/choice";
import { OriginalTagsContext } from "@/lib/colorLayers/originalTags";
import { BookColorTagStore } from "@/lib/colorLayers/store";
import type { Note, NoteTarget } from "@/lib/notes/api";
import { chapterNotesQuery } from "@/lib/notes/queries";
import type { WordPoint, WordSelection } from "@/lib/notes/selection";
import { useShowOthersNotes } from "@/lib/notes/showOthers";
import { useReadingTracking } from "@/lib/reading/settings";
import { useRangePaint } from "@/lib/reading/useRangePaint";
import { useReaderLevel } from "@/lib/revision/readerLevel";
import { useAfterPaint } from "@/lib/useAfterPaint";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { BookColorTags } from "./chapter/BookColorTags";
import { BookColumnTags, BookPaneTags } from "./chapter/BookColumnTags";
import { BookOriginalCard } from "./chapter/BookOriginalCard";
import { BookOriginalTags } from "./chapter/BookOriginalTags";
import {
  type BookOriginalEvents,
  BookOriginalWord,
  type OriginalLabels,
} from "./chapter/BookOriginalWord";
import {
  BookVerseNumber,
  BookWordButton,
  type BookWordEvents,
  REST_OF_WORD,
} from "./chapter/BookWordButton";
import { BookMarkStore, type BookNoteEntry, BookNoteMarkers } from "./chapter/bookMarks";
import { BookChapterReading, BookReadingStore, bookVerseKey } from "./chapter/bookReading";
import { ChapterMenu } from "./chapter/ChapterMenu";
import { ColorTagAction } from "./chapter/ColorTagAction";
import { ColumnToggles } from "./chapter/ColumnToggles";
import { type EditorRequest, requestEditor } from "./chapter/editorHandoff";
import { MaculaFooter } from "./chapter/MaculaFooter";
import { pageOriginalWords } from "./chapter/originalTagWords";
import { hasPosition } from "./chapter/pageMarks";
import { ReaderDock } from "./chapter/ReaderDock";
import { ReanchorNotice } from "./chapter/ReanchorNotice";
import { StudyToolContext } from "./chapter/StudyToolContext";
import { StudyToolHead } from "./chapter/StudyToolHead";
import { useActiveVerse } from "./chapter/useActiveVerse";
import { selectedTarget, useBookMarks } from "./chapter/useBookMarks";
import { useBookPages } from "./chapter/useBookPages";
import { useBookSpeakers } from "./chapter/useBookSpeakers";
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
import { printPagePath } from "./printLayouts/PrintPageEditor";

/** Position of a turned page, kept in the history entry: it survives a reload and a change of the version. */
interface BookLocationState {
  bookAt?: { chapter: number; verse: number; offset: number };
  bookEnd?: boolean;
  /** A printed page that was turned to, with other Bible books than the pages before. */
  bookSheet?: BookPlace;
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
const NO_WORDS: readonly BookWord[] = [];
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

/** A clicked word of the original text or the LXX. */
type OriginalEntry = Omit<OpenOriginal, "element">;
/** One that waits, with the element that was clicked. */
type PendingOriginal = OriginalEntry & { clicked: HTMLElement };

/** Not on the hidden neighbour of the shown page or column. */
const isOnScreen = (element: HTMLElement | null) => !!element && !element.closest("[inert]");

/** A side panel: the tools as tabs, the options of the chosen one and the verses on screen. */
function BookPanel({
  side,
  tools,
  active,
  german,
  onChange,
  children,
}: {
  side: ReaderSide;
  tools: readonly StudyTool[];
  active: StudyTool;
  /** The original text is on the pages: the tool `original` holds German and is named so. */
  german: boolean;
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
        tabs={tools.map((tool) => ({
          key: tool,
          label: t(`bible.sidePanel.tab.${german && tool === "original" ? "german" : tool}`),
        }))}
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
  // Speaker colours (roadmap 0041.5f): the words subscribe to the store, so a change of the setting renders none
  const speakerSetting = useSpeakerSetting();
  const [speakerStore] = useState(() => new SpeakerStore());
  // Colour layer (roadmap 0044.7f): `BookColorTags` in the page bar fills the store, every column draws behind its words
  const layerId = useActiveColorLayer();
  const [tagStore] = useState(() => new BookColorTagStore());
  // the columns with original text count their words apart (roadmap 0044.9f)
  const [originalTagStore] = useState(() => new BookColorTagStore());
  const layout = useReaderLayout();
  const detailId = useId();
  const sorted = useMemo(() => [...books].sort((a, b) => a.id - b.id), [books]);
  const at = sorted.findIndex((b) => b.id === ref.bookId);
  const book = sorted[at] as BibleStructureBook;
  const previousBook = sorted[at - 1];
  const nextBook = sorted[at + 1];
  const { maxPages, minFont } = useBookStageSettings();
  const text = useBookTextChoice();
  const laid = useBookPages({
    books: sorted,
    bookId: ref.bookId,
    level: reader.level,
    ready: reader.ready,
    text,
  });
  const { pages, geometry, printed } = laid;
  const texts = bookTextsOf(ref.bookId);
  /** The original text or the LXX is on the pages (not only chosen: until it is loaded they are German). */
  const onOriginal = laid.shownText !== "de";
  const chosenLxx = shownBookText(text, texts) === "lxx";
  /** The open Bible book is shown in Hebrew or Greek: also in the New Testament while the LXX is chosen. */
  const ownOriginal = onOriginal && !chosenLxx;
  /** The words of the laid out pages; with a printed edition they can reach into other Bible books. */
  const all = laid.words;
  /** Those of the open Bible book, which everything beside the page layout works on: they begin at `offset`. */
  const { words, offset } = useMemo(() => {
    const from = all?.findIndex((w) => w.book === ref.bookId) ?? -1;
    if (!all || from < 0) return { words: all && NO_WORDS, offset: 0 };
    const to = all.findLastIndex((w) => w.book === ref.bookId) + 1;
    return { words: from === 0 && to === all.length ? all : all.slice(from, to), offset: from };
  }, [all, ref.bookId]);

  const state = (location.state ?? {}) as BookLocationState;
  // `?v=1-5,7` (deep link from a reference) marks those verses; without a hash the first one is opened
  const passageVerses = useMemo(
    () => parseVerseSelection(new URLSearchParams(location.search).get("v")),
    [location.search],
  );
  const linked =
    verseOfHash(location.hash) ?? (passageVerses.size > 0 ? Math.min(...passageVerses) : undefined);
  let anchor: number | "end" | BookPlace = 0;
  if (words) {
    let own: number | undefined;
    if (state.bookAt) own = findWord(words, state.bookAt);
    else if (state.bookSheet && printed) anchor = state.bookSheet;
    else if (state.bookEnd && !printed) anchor = "end";
    else if (linked !== undefined) {
      own = findWord(words, { chapter: ref.chapter, verse: linked, offset: 0 });
    } else own = words.findIndex((w) => w.chapter === ref.chapter);
    if (own !== undefined) anchor = offset + Math.max(0, own);
  }

  /** Opens the page of a word of the laid out pages, and with it the address of its chapter. */
  const move = useCallback(
    (index: number) => {
      const word = all?.[index];
      if (!all || !word) return;
      let within = 0;
      while (
        all[index - within - 1]?.book === word.book &&
        all[index - within - 1]?.chapter === word.chapter &&
        all[index - within - 1]?.verse === word.verse
      ) {
        within++;
      }
      const bookId = word.book ?? ref.bookId;
      const path = chapterPath({ bookId, chapter: word.chapter });
      // the query of a link (`?v=`, `?note=`) holds as long as its chapter
      const same = bookId === ref.bookId && word.chapter === ref.chapter;
      navigate(same ? path + location.search : path, {
        replace: true,
        preventScrollReset: true,
        state: {
          bookAt: { chapter: word.chapter, verse: word.verse, offset: within },
        } satisfies BookLocationState,
      });
    },
    [all, ref.bookId, ref.chapter, location.search, navigate],
  );

  const turnPage = useStableCallbacks({
    over: (step: -1 | 1) => {
      const beside = laid.pageBeside(step);
      const target = beside && sorted.find((b) => b.id === beside.bookId);
      if (!beside || !target) return;
      // the chapter is only a first guess: the address follows the page once it is laid out
      const chapter = Math.min(Math.max(beside.chapter, 1), chapterCount(target));
      navigate(chapterPath({ bookId: target.id, chapter }), {
        replace: true,
        preventScrollReset: true,
        state: { bookSheet: { page: beside.page, last: step < 0 } } satisfies BookLocationState,
      });
    },
  }).over;
  const leave = useCallback(
    (step: -1 | 1) => {
      if (printed) turnPage(step);
      else if (step === 1 && nextBook) {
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
    [printed, turnPage, nextBook, previousBook, navigate],
  );

  const rangeOf = useCallback(
    (page: BookPageLayout) => {
      const first = all?.[page.columns[0]?.start ?? 0];
      const last = all?.[(page.columns[page.columns.length - 1]?.end ?? 1) - 1];
      if (!first || !last || last === all?.[(page.columns[0]?.start ?? 0) - 1]) return "";
      const named = (word: BookWord) => {
        const of = sorted.find((b) => b.id === word.book);
        return of ? `${bookName(of, i18n.language)} ${word.chapter},${word.verse}` : "";
      };
      const end = first.book === last.book ? `${last.chapter},${last.verse}` : named(last);
      return `${named(first)} – ${end}`;
    },
    [all, sorted, i18n.language],
  );

  const editionId = laid.edition?.id;
  const recordHref = useMemo(
    () =>
      signedIn && editionId !== undefined
        ? (page: number) => printPagePath(editionId, page)
        : undefined,
    [signedIn, editionId],
  );

  const { words: selection, sheet, sheetTools } = useReaderStores();
  const [card] = useState(() => new OriginalCardStore());
  const cardId = useId();
  /** A clicked word of the original text whose links to the German words are not loaded yet. */
  const pendingOriginal = useRef<PendingOriginal>(undefined);
  const activeIndex = typeof anchor === "number" ? anchor - offset : undefined;
  const activeAt = activeIndex === undefined ? undefined : words?.[activeIndex];
  const [reported, setReported] = useState<{ start: number; end: number; of: typeof all }>();
  // panels, word data and marks follow the turned page: it is painted first
  const report = useAfterPaint(
    useCallback((start: number, end: number, of: typeof all) => {
      setReported({ start, end, of });
    }, []),
  );
  const laidWords = useRef(all);
  laidWords.current = all;
  const onShow = useCallback(
    (start: number, end: number) => report(start, end, laidWords.current),
    [report],
  );
  /** The shown words of the open Bible book. */
  const shown = useMemo(() => {
    if (!reported || reported.of !== all) return undefined;
    const clip = (index: number) => Math.min(Math.max(index - offset, 0), words?.length ?? 0);
    return { start: clip(reported.start), end: clip(reported.end) };
  }, [reported, all, offset, words]);
  /** The word nearest to `index` on the shown part, if that holds some of its verse. */
  const shownWordOfVerse = (index: number) => {
    const word = words?.[index];
    if (!shown || !word) return index;
    const near = Math.min(Math.max(index, shown.start), shown.end - 1);
    const at = words?.[near];
    return at?.chapter === word.chapter && at.verse === word.verse ? near : index;
  };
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
      move(offset + index);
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

  const chapterOf = useStableCallbacks({
    of: (key: string): ChapterRef => {
      const index = tokens.indexOf(key);
      return { bookId: ref.bookId, chapter: words?.[index ?? -1]?.chapter ?? ref.chapter };
    },
  }).of;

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
  // links that open an editor (`?map=`, `?revise=`, `?speakers=`), once per link: choosing the book again stays
  useEffect(() => {
    const query = new URLSearchParams(location.search);
    // the speaker editor is for signed-in users only
    const asked = query.has("map") || query.has("revise") || (signedIn && query.has("speakers"));
    if (!asked || editorLink === location.key) return;
    editorLink = location.key;
    setReaderView("flow");
  }, [location.search, location.key, signedIn]);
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
    const first = index === undefined ? undefined : words?.[index];
    // the first line of a verse of the original text is found by its number
    const verse = document.querySelector<HTMLElement>(
      onOriginal
        ? `.book-number[data-verse="${first?.chapter}:${first?.verse}"]`
        : `[data-word-index="${index}"]`,
    );
    if (index !== undefined && verse && !verse.closest("[inert]")) {
      pendingReveal.current = undefined;
      revealWord(verse);
    }
  });

  // what waits for a word of one text would come up after switching back to it; German pages shown while another book
  // is loading end nothing
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs for every other choice
  useLayoutEffect(() => {
    pendingFocus.current = undefined;
    pendingReveal.current = undefined;
    pendingOriginal.current = undefined;
  }, [text]);
  // biome-ignore lint/correctness/useExhaustiveDependencies: the word of the card is gone with its text
  useLayoutEffect(() => card.close(), [laid.shownText]);

  // however a word was opened (click, step, "Zuletzt", original word): it becomes the active word, which stays visible
  const follow = useStableCallbacks({
    open: (key: string) => {
      const index = tokens.indexOf(key);
      if (index === undefined) return;
      // an original word can stand on this page and its German one on the next: the page stays
      const target = onOriginal && isOnScreen(wordElement(key)) ? shownWordOfVerse(index) : index;
      if (target !== activeIndex) move(offset + target);
    },
  }).open;
  useEffect(() => {
    let last = selection.selected()?.key;
    return selection.subscribe(() => {
      const key = selection.selected()?.key;
      if (key !== undefined && key !== last) {
        card.close();
        follow(key);
      }
      // the page goes back to where it was before the detail covered the word
      if (key === undefined && last !== undefined) undoReveal();
      last = key;
    });
  }, [selection, card, follow]);
  const clearNoteSelection = noteSelection.setSelection;
  /** A word of another Bible book on the page that was clicked: its book is opened, then the word. */
  const pendingOpen = useRef<{ bookId: number; index: number }>(undefined);
  useEffect(() => {
    const pending = pendingOpen.current;
    const token = pending?.bookId === ref.bookId ? tokens.get(pending.index) : undefined;
    if (!token) return;
    pendingOpen.current = undefined;
    const key = wordKey(token);
    selection.select(key);
    pendingFocus.current = key;
  });
  const turn = useCallback(
    (index: number) => {
      pendingOriginal.current = undefined;
      selection.close();
      clearNoteSelection(undefined);
      move(index);
    },
    [selection, move, clearNoteSelection],
  );
  // another Bible book on a shared printed page: notes and their selection belong to the book before
  const openBook = useRef(ref.bookId);
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs for every other Bible book
  useEffect(() => {
    if (openBook.current === ref.bookId) return;
    openBook.current = ref.bookId;
    setChosenChapter(ref.chapter);
    noteActions.reset();
    noteSelection.reset();
  }, [ref.bookId]);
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
  if (!state.bookAt && !state.bookSheet) arrival.current = location.key;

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
    germanOriginal: onOriginal,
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
  const [marks] = useState(() => new BookMarkStore());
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
  // German beside the original text: the words of the pages once more, without what belongs to the page only
  const paneEvents = useStableCallbacks<BookWordEvents>({
    click: (event, word) => {
      chooseWordElement(event.currentTarget);
      controls.toggleWord(wordKey(word), event);
    },
    pointerDown: () => selection.hover(undefined),
    pointerMove: () => {},
    pointerEnter: () => {},
    contextMenu: () => {},
    hover: (event, key) => {
      pointWordElement(event.currentTarget as HTMLElement);
      controls.hoverWord(event, key);
    },
    unhover: () => selection.hover(undefined),
  });
  const germanOf = useMemo(() => {
    if (!onOriginal) return undefined;
    return (chapter: number, verse: number): ReactNode => {
      const parts: ReactNode[] = [];
      const first = starts.get(`${chapter}:${verse}`) ?? words?.length ?? 0;
      for (let index = first; ; index++) {
        const word = words?.[index];
        if (word?.chapter !== chapter || word.verse !== verse) {
          return (
            <>
              <BookPaneTags store={tagStore} first={first} last={index - 1} />
              {/* above the colour tags */}
              <span className="relative">{parts}</span>
            </>
          );
        }
        parts.push(
          <Fragment key={index}>
            <BookWordButton
              pane
              tokens={tokens}
              words={selection}
              marks={marks}
              speakers={speakerStore}
              tags={tagStore}
              events={paneEvents}
              index={index}
              text={word.text}
              detailId={detailId}
              label={wordLabel}
            />{" "}
          </Fragment>,
        );
      }
    };
  }, [
    onOriginal,
    starts,
    words,
    tokens,
    selection,
    marks,
    speakerStore,
    paneEvents,
    detailId,
    wordLabel,
    tagStore,
  ]);
  const { tskTools, pane, renderSheetTool } = useStudyViews({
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
    onVerse: controls.goToVerse,
    onNote: detailActions.note,
    hasColumn: false,
    inlineSwitch: false,
    speakers: { store: speakerStore, setting: speakerSetting },
    germanOf: germanOf && ((verse) => germanOf(ref.chapter, verse)),
  });

  const search = useSearchMarks(books, ref, reader.level, chapters);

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
    tools: [
      // with the original text on the pages the tool `original` shows German and needs no original words
      ...[...(leftMode ? [leftMode] : []), ...(rightMode ? [rightMode] : []), ...sheetTools].filter(
        (tool) => !(onOriginal && tool === "original"),
      ),
      // the words on the pages lead to their German ones
      ...(ownOriginal ? (["original"] as const) : []),
      // a Septuagint word takes the speaker colour and the colour tags of the Hebrew words it renders
      ...(chosenLxx && onOriginal && speakerSetting !== "off" ? (["lxx"] as const) : []),
      ...(chosenLxx && onOriginal && layerId !== undefined ? (["lxx", "original"] as const) : []),
    ],
    showOriginal: (leftMode === "original" && !onOriginal) || ownOriginal,
    tskCurate: side.tskCurate,
    onlyHighlighted: side.onlyHighlighted,
    lxxForm: side.lxxForm,
    words: selection,
    syntaxStore: side.syntaxStore,
  });

  const speakers = useBookSpeakers({
    store: speakerStore,
    bookId: ref.bookId,
    level: reader.level,
    setting: speakerSetting,
    chapters: visibleChapters,
    versesOf,
    studies: study.studies,
  });
  const legend = useMemo(
    () =>
      // speaker colours and a layer are separate views, so only one of the two is on
      layerId !== undefined ? (
        <BookColorTags
          layerId={layerId}
          bookId={ref.bookId}
          level={reader.level}
          chapters={chapters}
          versesOf={versesOf}
          starts={starts}
          store={tagStore}
          fewLxxLinks={study.fewLxxLinks}
        />
      ) : speakerSetting === "off" ? undefined : (
        <SpeakerLegend
          variant="bar"
          entries={speakers.entries}
          status={speakers.status}
          mode={speakerSetting}
          onRetry={speakers.retry}
        />
      ),
    [
      layerId,
      ref.bookId,
      reader.level,
      chapters,
      versesOf,
      starts,
      tagStore,
      study.fewLxxLinks,
      speakerSetting,
      speakers.entries,
      speakers.status,
      speakers.retry,
    ],
  );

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
      turn(offset + Math.max(first, shown?.start ?? 0));
      marked.reveal();
    },
  });
  // what was hovered is gone with its page
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs for every other part shown
  useEffect(() => {
    marks.hover();
    selection.hoverOriginals([]);
    // the shown part is reported after its painting: a word that was clicked before stays open
    const element = card.opened()?.element;
    if (element && !(element.isConnected && isOnScreen(element))) card.close();
  }, [marks, selection, card, visible]);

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
  const openCard = (entry: OriginalEntry, element: HTMLElement) => {
    selection.close();
    card.toggle({ ...entry, element });
    // its verse becomes the active one, on this page
    if (!card.opened() || entry.bookId !== ref.bookId) return;
    if (entry.chapter === activeAt?.chapter && entry.verse === activeAt.verse) return;
    const first = firstWordOf(entry.chapter, entry.verse);
    if (first >= 0) move(offset + shownWordOfVerse(first));
  };
  /** Opens the clicked original word as soon as it is known whether a German word is mapped to it. */
  const openOriginal = () => {
    const pending = pendingOriginal.current;
    if (pending?.bookId !== ref.bookId) return;
    const { clicked, ...entry } = pending;
    // the pages can have been laid out anew; two verses can share a word (1 Samuel 20:42 and 21:1)
    const same = clicked.isConnected && clicked.dataset.originalId === String(entry.id);
    const element = same
      ? clicked
      : [...document.querySelectorAll<HTMLElement>(`[data-original-id="${entry.id}"]`)].find(
          isOnScreen,
        );
    if (!element) return;
    const key = selection.germanKeyOf(entry.id);
    const known =
      study.statusOf("original") === "error" ||
      (versesOf.has(entry.chapter) && study.studies.get(entry.chapter)?.ready.has("original"));
    if (key === undefined && !known) return;
    pendingOriginal.current = undefined;
    if (key === undefined) openCard(entry, element);
    else {
      chooseWordElement(element);
      controls.toggleWord(key, { detail: entry.focus ? 0 : 1 });
    }
  };
  useEffect(openOriginal);
  const originalEvents = useStableCallbacks<BookOriginalEvents>({
    click: (event, item) => {
      const at = item.verse?.start ?? 0;
      const word = all?.[at];
      if (item.id === undefined || !word) return;
      const entry: OriginalEntry = {
        id: item.id,
        lxx: item.verse?.lxx === true,
        text: item.text,
        bookId: word.book ?? ref.bookId,
        chapter: word.chapter,
        verse: word.verse,
        focus: event.detail === 0,
      };
      if (entry.lxx) {
        openCard(entry, event.currentTarget);
        return;
      }
      // a word of another Bible book on the page: its book is opened first, at the part of the verse that is shown
      if (entry.bookId !== ref.bookId) {
        const near = reported?.of === all ? Math.max(at, reported?.start ?? 0) : at;
        turn(near < (item.verse?.end ?? 0) ? near : at);
      }
      pendingOriginal.current = { ...entry, clicked: event.currentTarget };
      openOriginal();
    },
    hover: (event, item) => {
      if (item.id === undefined) return;
      if (event.type === "focus") {
        // after a click the focus says nothing
        if (!event.currentTarget.matches(":focus-visible")) return;
      } else if ("pointerType" in event && (event.pointerType === "touch" || event.buttons !== 0)) {
        return;
      }
      const word = item.verse && all?.[item.verse.start];
      if (!item.verse?.lxx) selection.hoverOriginals([item.id]);
      else if (word?.book === ref.bookId) panel.hoverLxxWord(word.chapter, word.verse, item.id);
    },
    unhover: () => selection.hoverOriginals([]),
  });
  const { closeCard } = useStableCallbacks({
    closeCard: () => {
      const element = card.opened()?.element;
      const inCard = document.activeElement?.closest(".book-original-card") != null;
      card.close();
      if (inCard) element?.focus({ preventScroll: true });
    },
  });
  const { selectVerse, openNote, actOnSelection, cancelSelection } = useStableCallbacks({
    selectVerse: (index: number, verse: number) => {
      const first = firstWordOf(words?.[index]?.chapter ?? ref.chapter, verse);
      if (first < 0) return;
      turn(offset + first);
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
  const actionExtra = useCallback(
    (selected: WordSelection, chapter: number) =>
      signedIn ? (
        <ColorTagAction
          floating
          // the points of the book count the chapter into the verse
          selection={{
            ...selected,
            anchor: { ...selected.anchor, verse: selected.anchor.verse % 1000 },
            focus: { ...selected.focus, verse: selected.focus.verse % 1000 },
          }}
          verses={versesOf.get(chapter) ?? []}
          chapter={{ bookId: ref.bookId, chapter }}
          level={reader.level}
          onDone={cancelSelection}
        />
      ) : undefined,
    [signedIn, versesOf, ref.bookId, reader.level, cancelSelection],
  );
  useBookMarks({
    marks,
    actionExtra,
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

  const openOther = useStableCallbacks({
    word: (index: number) => {
      const bookId = all?.[index]?.book;
      if (bookId === undefined) return;
      const first = all?.findIndex((w) => w.book === bookId) ?? 0;
      pendingOpen.current = { bookId, index: index - first };
      turn(index);
    },
  }).word;
  const originalLabels = useMemo<OriginalLabels>(() => {
    const named = (key: "bible.sidePanel.selectOriginal" | "bible.book.text.openWord") => {
      const labels = new Map<string, string>();
      return (original: string) => {
        let label = labels.get(original);
        if (label === undefined) {
          label = t(key, { original });
          labels.set(original, label);
        }
        return label;
      };
    };
    return {
      linked: named("bible.sidePanel.selectOriginal"),
      own: named("bible.book.text.openWord"),
      partial: t("bible.book.text.partial"),
    };
  }, [t]);
  const count = words?.length ?? 0;
  const originalWords = useMemo(
    () => (pages && all ? pageOriginalWords(pages, all, offset, offset + count) : []),
    [pages, all, offset, count],
  );
  const originalIndexes = useMemo(
    () => new Map(originalWords.map((word, index) => [word.id, index])),
    [originalWords],
  );
  // the pages count the words of everything laid out, what hangs on them those of the open Bible book
  const content = useMemo<BookPageContent>(() => {
    const own = (index: number) => index >= offset && index < offset + count;
    const verseKeyOf = ({ verse }: BookLineItem) => {
      if (!verse || verse.end <= verse.start || !own(verse.start)) return undefined;
      const word = all?.[verse.start];
      return word && `${word.chapter}:${word.verse}`;
    };
    return {
      renderWord: (index, text, part) =>
        own(index) ? (
          <BookWordButton
            tokens={tokens}
            words={selection}
            marks={marks}
            speakers={speakerStore}
            tags={tagStore}
            events={events}
            index={index - offset}
            text={text}
            part={part}
            detailId={detailId}
            label={wordLabel}
          />
        ) : (
          <Button
            variant="inline"
            className="p-0!"
            aria-label={wordLabel(part ? (all?.[index]?.text ?? text) : text)}
            {...(part === "end" && REST_OF_WORD)}
            onClick={() => openOther(index)}
          >
            {text}
          </Button>
        ),
      renderSurface: ({ first, last, cutStart, cutEnd }, margin) => (
        <BookColumnTags
          store={tagStore}
          first={first - offset}
          last={last - offset}
          cutStart={cutStart}
          cutEnd={cutEnd}
          margin={margin}
        />
      ),
      renderOriginalSurface: (items, margin) => {
        const found = items.flatMap((item) =>
          item.addition ? [] : (originalIndexes.get(item.id ?? 0) ?? []),
        );
        const first = found[0];
        const last = found.at(-1);
        return first === undefined || last === undefined ? null : (
          <BookColumnTags
            store={originalTagStore}
            first={first}
            last={last}
            cutStart={false}
            cutEnd={false}
            original
            margin={margin}
            pointed={ref.bookId < 40 && !chosenLxx}
          />
        );
      },
      renderOriginal: (item) => (
        <BookOriginalWord
          item={item}
          tags={originalTagStore}
          tagIndex={item.addition ? undefined : originalIndexes.get(item.id ?? 0)}
          words={selection}
          speakers={speakerStore}
          verseKey={verseKeyOf(item)}
          card={card}
          events={originalEvents}
          labels={originalLabels}
          detailId={detailId}
          cardId={cardId}
        />
      ),
      renderNumber: (index, verse, label) =>
        own(index) ? (
          <BookVerseNumber
            active={marked}
            reading={readingStore}
            chapter={words?.[index - offset]?.chapter ?? 0}
            verse={verse}
            label={label}
            index={index - offset}
            onSelect={selectVerse}
          />
        ) : (
          label
        ),
      renderMargin: (from, to) =>
        to >= offset && from < offset + count ? (
          <BookNoteMarkers
            marks={marks}
            from={Math.max(from - offset, 0)}
            to={Math.min(to - offset, count - 1)}
            onOpen={openNote}
          />
        ) : null,
    };
  }, [
    all,
    words,
    offset,
    count,
    openOther,
    tokens,
    selection,
    marks,
    speakerStore,
    events,
    detailId,
    wordLabel,
    marked,
    readingStore,
    selectVerse,
    openNote,
    card,
    cardId,
    originalEvents,
    originalLabels,
    tagStore,
    originalTagStore,
    originalIndexes,
    chosenLxx,
    ref.bookId,
  ]);

  const keys = useStableCallbacks({
    escape: (event: KeyboardEvent) => {
      if (escapeTaken(event)) return;
      if (event.key === "Escape" && card.opened()) {
        event.preventDefault();
        closeCard();
        return;
      }
      if (controls.escapeKey(event)) return;
      if (event.key === "Escape") {
        if (noteSelection.selection) noteSelection.setSelection(undefined);
        else if (noteActions.reanchor) noteActions.setReanchor(undefined);
        return;
      }
      if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
      if (event.key === "t") {
        event.preventDefault();
        // a focused word is gone with its text
        const area = document.querySelector<HTMLElement>(".book-area");
        const focused = document.activeElement;
        if (area?.contains(focused) || focused?.closest(".book-original-card")) {
          area?.focus({ preventScroll: true });
        }
        nextBookText(texts);
        return;
      }
      // N: notes of the selected words, else of the chapter
      if (event.key !== "n") return;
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
      speakers: speakerStore,
      germanOf,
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
    speakerStore,
    germanOf,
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
      german={onOriginal}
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
      {tool === "places" ? (
        // of the chapter in the address, also where the next one begins on the page
        pane(tool)
      ) : (
        <VerseListPane
          tool={tool}
          verses={visible}
          studies={study.studies}
          active={marked}
          context={listContext}
          onSelect={panel.select}
        />
      )}
      {/* below the list, which alone is light while it shows colour tags */}
      <LightSurfacesContext value={false}>
        {tool === "syntax" && side.syntax.data && (
          <MaculaFooter tool="syntax" language={side.syntax.data.language} />
        )}
        {/* the German panel shows the marks of a Septuagint word hovered on the pages */}
        {(tool === "lxx" || (tool === "original" && onOriginal && chosenLxx)) &&
          study.lxxHasMacula && <MaculaFooter tool="lxx" language="hebrew" />}
      </LightSurfacesContext>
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
  const status = laid.fontError ? (
    retry(t("bible.book.fontError"), laid.fontError)
  ) : laid.retry ? (
    retry(t("bible.chapter.error"), laid.retry)
  ) : all && all.length === 0 ? (
    <p className="text-fg-muted">{t("bible.chapter.empty")}</p>
  ) : (
    <p role="status" className="text-fg-muted">
      {t("bible.chapter.loading")}
    </p>
  );

  return (
    <OriginalTagsContext value={tagStore.originals}>
      <StudyToolContext value={renderSheetTool}>
        {layerId !== undefined && originalWords.length > 0 && (
          <BookOriginalTags
            source={tagStore.originals}
            store={originalTagStore}
            words={originalWords}
            studies={study.studies}
          />
        )}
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
          <ReaderViewMenu
            chapter={{
              id: chapterId(book.id, ref.chapter),
              name: `${bookName(book, i18n.language)} ${ref.chapter}`,
            }}
          />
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
        <div
          ref={layoutRef}
          className="book-layout"
          data-columns={side.columns}
          data-speakers={speakerSetting === "off" ? undefined : speakerSetting}
          data-tagged={layerId === undefined ? undefined : ""}
        >
          {leftMode && panelOf("left", leftMode)}
          <BookView
            bookId={printed ? 0 : book.id}
            geometry={geometry}
            maxPages={maxPages}
            minFont={minFont}
            pages={pages}
            words={all}
            anchor={anchor}
            rangeOf={rangeOf}
            hasPreviousBook={printed ? !!laid.hasPrevious : !!previousBook}
            hasNextBook={printed ? !!laid.hasNext : !!nextBook}
            onMove={turn}
            onLeave={leave}
            content={content}
            arrival={arrival.current}
            recordHref={recordHref}
            texts={texts}
            barStart={legend}
            onShow={onShow}
            onArrow={keys.arrow}
            areaProps={paint}
            strip={
              search.bar || noteActions.reanchor || laid.gone ? (
                <>
                  {laid.gone && (
                    <div role="status" className="flex flex-wrap items-center gap-3 text-sm">
                      <p>{t("bible.book.editionGone")}</p>
                      <Button
                        variant="secondary"
                        size="sm"
                        onClick={() => setBookEdition(undefined)}
                      >
                        {t("bible.book.editionGoneOk")}
                      </Button>
                    </div>
                  )}
                  {search.bar && (
                    <SearchMarkBar
                      {...search.bar}
                      note={onOriginal ? t("search.mark.germanOnly") : undefined}
                    />
                  )}
                  <ReanchorNotice
                    notes={noteActions}
                    chapterLabel={`${bookName(book, i18n.language)} ${chosenChapter}`}
                  />
                </>
              ) : undefined
            }
            overlay={
              (wordsFailed || laid.originalLoading || laid.retryOriginal) && (
                <div className="absolute inset-x-0 top-0 flex flex-col items-center">
                  {wordsFailed && retry(t("bible.chapter.error"), retryWords)}
                  {laid.originalLoading && (
                    <p role="status" className="book-overlay">
                      {t(chosenLxx ? "bible.book.text.loadingLxx" : "bible.book.text.loading")}
                    </p>
                  )}
                  {laid.retryOriginal && (
                    <div className="book-overlay">
                      {retry(
                        t(chosenLxx ? "bible.book.text.errorLxx" : "bible.book.text.error"),
                        laid.retryOriginal,
                      )}
                    </div>
                  )}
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
            chapterName={chapterName}
            actions={detailActions}
            canEditMapping={signedIn}
            takesFocus={detailTakesFocus}
            sheet={sheet}
            activeVerse={activeVerse}
            level={reader.level}
            chapterOf={chapterOf}
            lxxAvailable={side.lxxAvailable}
            germanOriginal={onOriginal}
            syntaxAvailable={side.syntaxAvailable}
          />
        </div>
        <WordHoverTip store={selection} />
        <BookOriginalCard id={cardId} store={card} books={books} onClose={closeCard} />
        {tracked &&
          chapters.map((chapter) => (
            <BookChapterReading
              key={`${ref.bookId}-${chapter}`}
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
            germanOriginal={onOriginal}
          />
        )}
      </StudyToolContext>
    </OriginalTagsContext>
  );
}
