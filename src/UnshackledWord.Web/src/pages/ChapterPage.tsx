import { useQueryClient } from "@tanstack/react-query";
import {
  Fragment,
  type FocusEvent as ReactFocusEvent,
  type MouseEvent as ReactMouseEvent,
  type PointerEvent as ReactPointerEvent,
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
import { Link, useLocation, useNavigate, useParams } from "react-router";
import { AgentRunDialog } from "@/components/AgentRunDialog";
import { BookChapterPicker } from "@/components/BookChapterPicker";
import { Button } from "@/components/Button";
import { ChapterEndNav } from "@/components/ChapterEndNav";
import { EmptyState } from "@/components/EmptyState";
import { HeaderSlot } from "@/components/HeaderSlot";
import { Icon } from "@/components/Icon";
import { MappingEditor, type MappingSaveError } from "@/components/MappingEditor";
import { NoteMarker } from "@/components/NoteMarker";
import { NotesOverlay, type NotesOverlayRequest, noteTarget } from "@/components/NotesOverlay";
import { OriginalVerse } from "@/components/OriginalVerse";
import { ReaderColumns } from "@/components/ReaderColumns";
import { ReaderWide } from "@/components/ReaderWide";
import { ReadingVerseNumber } from "@/components/ReadingVerseNumber";
import { RevisionEditor } from "@/components/RevisionEditor";
import { SearchMarkBar, type SearchMarkStatus } from "@/components/SearchMarkBar";
import { Switch } from "@/components/Switch";
import { VersionMenu } from "@/components/VersionMenu";
import { track, trackRevisionLevel } from "@/lib/analytics";
import { ApiError, describeApiError, describeApiErrors } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole, isAdmin } from "@/lib/auth/roles";
import { adjacentChapter, bookName, chapterPath, parseChapterParams } from "@/lib/bible/books";
import {
  chapterWordsQuery,
  useBibleStructure,
  useChapterWords,
  useNoBibleText,
} from "@/lib/bible/queries";
import { isPaneTool, type PaneTool, type StudyTool } from "@/lib/bible/readerLayout";
import { revealWord, wordElement } from "@/lib/bible/revealWord";
import { StudySheetStore, useRequestedTools } from "@/lib/bible/studySheet";
import type { BibleStructureBook, ChapterRef, VerseWords, WordToken } from "@/lib/bible/types";
import { useReaderLayout } from "@/lib/bible/useReaderLayout";
import { useSaveVerseMapping, useVerseMapping } from "@/lib/bible/verseMapping";
import { VERSE_NUMBER_GUTTER } from "@/lib/bible/verseNumberStyle";
import {
  isVerseSearchQuery,
  useVerseChapterMatches,
  useVerseNeighbours,
} from "@/lib/bible/verseSearch";
import { parseVerseSelection } from "@/lib/bible/verseSelection";
import { hasWordDetail, type ReaderWordRef, WordSelectionStore } from "@/lib/bible/wordSelection";
import { wordKey } from "@/lib/bible/words";
import { anchorFor, type Note, type NoteTarget, noteEndVerse, noteVerse } from "@/lib/notes/api";
import { useChapterNotes, useUpdateNote } from "@/lib/notes/queries";
import {
  isWordSelected,
  noteMarkerWord,
  selectionRange,
  selectionTarget,
  type WordPoint,
  type WordSelection,
} from "@/lib/notes/selection";
import { useShowOthersNotes } from "@/lib/notes/showOthers";
import { useReadingTracking } from "@/lib/reading/settings";
import { useChapterReading } from "@/lib/reading/useChapterReading";
import { useRangePaint } from "@/lib/reading/useRangePaint";
import { reviewMarkers, toMappingData } from "@/lib/revision/mapping";
import { useRevisionMapping, useSaveRevisionMapping } from "@/lib/revision/queries";
import { useReaderLevel } from "@/lib/revision/readerLevel";
import {
  isGrammarQuery,
  useGrammarChapterMatches,
  useGrammarNeighbours,
} from "@/lib/search/grammarSearch";
import {
  markedSearch,
  setSearchMark,
  setSearchOpen,
  useSearchState,
} from "@/lib/search/searchState";
import { useSubmittedQuery } from "@/lib/search/useSubmittedQuery";
import { useMediaQuery } from "@/lib/useMediaQuery";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { ChapterMenu } from "./chapter/ChapterMenu";
import { ChapterReadingStatus } from "./chapter/ChapterReadingStatus";
import { EyeCrossReferences } from "./chapter/EyeCrossReferences";
import { NoteSelectionAction } from "./chapter/NoteSelectionAction";
import { ReaderDock } from "./chapter/ReaderDock";
import { type PageMark, ReaderWord } from "./chapter/ReaderWord";
import { StudyToolContext } from "./chapter/StudyToolContext";
import { StudyToolHead } from "./chapter/StudyToolHead";
import { SyntaxFooter } from "./chapter/SyntaxFooter";
import { TskLinkHint } from "./chapter/TskLinkHint";
import { useActiveVerse } from "./chapter/useActiveVerse";
import { useChapterSidePanel } from "./chapter/useChapterSidePanel";
import { useTskLinkMode } from "./chapter/useTskLinkMode";
import { VerseActions } from "./chapter/VerseActions";
import type { TskTools } from "./chapter/VerseReferences";
import { VerseRefsCompact } from "./chapter/VerseRefsCompact";
import { VerseRefsRow } from "./chapter/VerseRefsRow";
import { VerseRow } from "./chapter/VerseRow";
import { VerseNumber } from "./chapter/VerseSelect";
import { VerseSide } from "./chapter/VerseSide";
import { VerseStudyPane } from "./chapter/VerseStudyPane";
import { WordDetailPanel } from "./chapter/WordDetailPanel";
import { WordHoverTip } from "./chapter/WordHoverTip";

const NO_IDS: ReadonlySet<number> = new Set();

const NO_VERSES: VerseWords[] = [];
/** Touch: holding a word this long marks it as the first word of a note selection. */
const LONG_PRESS_MS = 500;
/** A touch that moves further than this (px) is a scroll, not a long press. */
const LONG_PRESS_SLOP = 10;
/** After a drag or a long press the click that follows must not open the word detail. */
const CLICK_SUPPRESS_MS = 400;

/** `shown`: positions in the shown verse, `base`: Elb1871 positions. */
const hasPosition = (
  positions: { shown: ReadonlySet<number>; base: ReadonlySet<number> } | undefined,
  word: WordToken,
) =>
  positions !== undefined &&
  ((word.position !== undefined && positions.shown.has(word.position)) ||
    (word.basePosition !== undefined && positions.base.has(word.basePosition)));

function isTypingTarget(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  return (
    target instanceof HTMLInputElement ||
    target instanceof HTMLTextAreaElement ||
    target instanceof HTMLSelectElement ||
    target.isContentEditable
  );
}

export function ChapterPage() {
  const { t, i18n } = useTranslation();
  const params = useParams();
  const navigate = useNavigate();
  const location = useLocation();
  const queryClient = useQueryClient();
  const auth = useAuth();
  const canRevise = hasWriteRole(auth.user);
  const signedIn = auth.status === "authenticated";
  const structure = useBibleStructure();
  const noText = useNoBibleText();
  const books = structure.data;

  const ref = parseChapterParams(params.bookId, params.chapter, books);
  const reader = useReaderLevel();
  const verses = useChapterWords(books && reader.ready ? ref : null, reader.level);
  const { tracking, setTracking } = useReadingTracking();
  const verseNumbers = useMemo(() => verses.data?.map((v) => v.verse) ?? [], [verses.data]);
  const { reading } = useChapterReading(ref, signedIn && tracking, verseNumbers);
  const paint = useRangePaint(reading?.store, verseNumbers);
  /** Open and hovered word (roadmap 0039.1f), outside React: the page does not re-render when they change. */
  const [words] = useState(() => new WordSelectionStore());
  useLayoutEffect(() => words.setVerses(verses.data ?? NO_VERSES), [words, verses.data]);
  /** Verse whose study data the side column shows; outside React too, so only the rows that change re-render. */
  const activeVerse = useActiveVerse(ref, verseNumbers, words);
  /** State of the study sheet of small screens, outside React: opening it or changing its tab does not re-render the page. */
  const [sheet] = useState(() => new StudySheetStore());
  const sheetTools = useRequestedTools(sheet);
  const layout = useReaderLayout();
  const [editingVerse, setEditingVerse] = useState<number>();
  const [verseView, setVerseView] = useState<"original" | "align">("original");
  /** Verse whose revision panel is open; independent of the original-text / mapping view (eye icon). */
  const [reviseVerse, setReviseVerse] = useState<number>();
  /** Range the "KI neu zuordnen" dialog was opened with (a verse from the mapping editor, the chapter from its header). */
  const [aiRange, setAiRange] = useState<{ fromVerse: number; toVerse?: number }>();
  const [showLemma, setShowLemma] = useState(false);
  const [showStrongs, setShowStrongs] = useState(false);
  const [showMorphology, setShowMorphology] = useState(false);
  const colRef = useRef<HTMLDivElement>(null);
  const editTriggerRef = useRef<HTMLElement | null>(null);
  const revisionTriggerRef = useRef<HTMLElement | null>(null);
  const detailId = useId();

  const verseRef = ref && editingVerse !== undefined ? { ...ref, verse: editingVerse } : null;
  // A verse revised at the reader's level has its own mapping (RevisionWords ids); the legacy editor is only for base verses.
  const revisedId = verses.data?.find((v) => v.verse === editingVerse)?.revised?.revisionVerseId;
  const baseMapping = useVerseMapping(revisedId !== undefined ? null : verseRef);
  const revisionMapping = useRevisionMapping(revisedId ?? null);
  const mapping = revisedId !== undefined ? revisionMapping : baseMapping;
  const mappingData = useMemo(
    () =>
      revisedId !== undefined
        ? revisionMapping.data && toMappingData(revisionMapping.data, canRevise)
        : baseMapping.data,
    [revisedId, revisionMapping.data, baseMapping.data, canRevise],
  );
  const reviewWords = useMemo(
    () =>
      revisedId !== undefined && revisionMapping.data
        ? reviewMarkers(revisionMapping.data)
        : undefined,
    [revisedId, revisionMapping.data],
  );
  const saveBaseMapping = useSaveVerseMapping();
  const saveRevisionMapping = useSaveRevisionMapping();
  const saveMapping = revisedId !== undefined ? saveRevisionMapping : saveBaseMapping;
  const [hoveredOriginalId, setHoveredOriginalId] = useState<number>();
  const eyeOriginalOpen = editingVerse !== undefined && verseView === "original";
  /** Only the open original-text view needs the hovered German word; otherwise a hover leaves the page alone. */
  const hoveredWord = useSyncExternalStore(words.subscribe, () =>
    eyeOriginalOpen ? words.hovered()?.word : undefined,
  );
  /** German and original word ids linked to the hovered word in the open original-text view. */
  const linked = useMemo(() => {
    const german = new Set<number>();
    const original = new Set<number>();
    const links = verseView === "original" ? (mappingData?.links ?? []) : [];
    // revision words are linked by their revision word id, base words by the Elb1871 id
    const hoveredLinkId = revisedId !== undefined ? hoveredWord?.revisionWordId : hoveredWord?.id;
    for (const l of links) {
      if (l.stepWordId === undefined) continue;
      if (hoveredLinkId === l.elbWordId || hoveredOriginalId === l.stepWordId) {
        german.add(l.elbWordId);
        original.add(l.stepWordId);
      }
    }
    return { german, original };
  }, [mappingData, verseView, hoveredWord, hoveredOriginalId, revisedId]);

  // Search marks (roadmap 0029.2f, 0029.10f): the overlay's query, while "Treffer im Text markieren" is on, marks its
  // matches in the open chapter. The engine is the grammar search (original words by their StepGreekWords id, German
  // words by their Elb1871 position) or the verse search (German words only: by Elb1871 position, or by the position
  // in the shown variant for a revised verse). Variant words are matched through `basePosition`; a variant-only word
  // is never marked by an Elb1871 position. From lg both overlay columns are shown.
  const wideSearch = useMediaQuery("(min-width: 64rem)");
  const search = useSearchState();
  const { query: submittedSearch } = useSubmittedQuery(search.query);
  const marked = ref
    ? markedSearch({ ...search, query: submittedSearch }, isGrammarQuery, wideSearch)
    : null;
  const markQuery = marked?.query ?? "";
  const grammarMark = marked?.engine === "grammar" ? markQuery : "";
  const verseMark = marked?.engine === "verses" ? markQuery : "";
  const verseMarkInvalid = verseMark !== "" && !isVerseSearchQuery(verseMark);
  const markBook = ref?.bookId ?? 0;
  const markChapter = ref?.chapter ?? 0;
  const grammarMatches = useGrammarChapterMatches(grammarMark, markBook, markChapter);
  const grammarNeighbours = useGrammarNeighbours(grammarMark, markBook, markChapter);
  const verseMatches = useVerseChapterMatches(verseMark, markBook, markChapter, reader.level);
  const verseNeighbours = useVerseNeighbours(verseMark, markBook, markChapter, reader.level);
  const chapterMatches = verseMark !== "" ? verseMatches : grammarMatches;
  const hitNeighbours = verseMark !== "" ? verseNeighbours : grammarNeighbours;
  const searchMarks = useMemo(() => {
    const german = new Map<number, ReadonlySet<number>>();
    const revisedGerman = new Map<number, ReadonlySet<number>>();
    const original = new Map<number, ReadonlySet<number>>();
    if (grammarMark !== "") {
      for (const verse of grammarMatches.data?.verses ?? []) {
        german.set(verse.verse, new Set(verse.germanPositions));
        original.set(verse.verse, new Set(verse.originalWordIds));
      }
    } else if (verseMark !== "") {
      for (const verse of verseMatches.data?.verses ?? []) {
        (verse.revised ? revisedGerman : german).set(verse.verse, new Set(verse.positions));
      }
    }
    return { german, revisedGerman, original };
  }, [grammarMark, verseMark, grammarMatches.data, verseMatches.data]);
  const markStatus: SearchMarkStatus = verseMarkInvalid
    ? "incomplete"
    : chapterMatches.isError
      ? chapterMatches.error instanceof ApiError && chapterMatches.error.status === 400
        ? "incomplete"
        : "error"
      : chapterMatches.isPending
        ? "loading"
        : (chapterMatches.data?.total ?? 0) > 0
          ? "hits"
          : "none";

  // Study data (TSK / Grundtext / Satzbau / LXX / similar verses): in the left column, or under each verse without one.
  const side = useChapterSidePanel({
    ref,
    layout,
    level: reader.level,
    canRevise,
    colRef,
    eyeOriginalOpen,
    words,
    activeVerse,
    sheetTools,
  });
  const {
    sideMode,
    changeSideMode,
    lxxAvailable,
    syntaxAvailable,
    showTsk,
    crossReferences,
    referencesByVerse,
    tskLinkedWords,
    pillWords,
    nextMode,
  } = side;
  const hasLeftColumn = layout.left.length > 0;
  // Notes (roadmap 0023): markers at verse numbers, words and the heading open the notes overlay (`NotesOverlay`,
  // also `N`). MDXEditor is only fetched once a note is shown or written (lazy chunks inside the overlay).
  const { showOthers, setShowOthers } = useShowOthersNotes();
  const notes = useChapterNotes(books ? ref : null, reader.level, showOthers);
  /** Words notes sit on their last shown word; verse, range, drifted and unmapped notes at the verse number. */
  const noteMarkers = useMemo(() => {
    const byVerse = new Map<number | "chapter", Note[]>();
    const byWord = new Map<string, Note[]>();
    const ranges: { start: number; end: number; own: boolean }[] = [];
    const shown = new Map((verses.data ?? []).map((v) => [v.verse, v]));
    for (const note of notes.data ?? []) {
      const verse = noteVerse(note);
      const word = verse === undefined ? undefined : noteMarkerWord(note, shown.get(verse));
      if (word !== undefined) {
        byWord.set(word, [...(byWord.get(word) ?? []), note]);
        continue;
      }
      const key = verse ?? "chapter";
      byVerse.set(key, [...(byVerse.get(key) ?? []), note]);
      const end = noteEndVerse(note);
      if (verse !== undefined && end !== undefined && end > verse) {
        ranges.push({ start: verse, end, own: note.isOwn });
      }
    }
    return { byVerse, byWord, ranges };
  }, [notes.data, verses.data]);
  const [notesRequest, setNotesRequest] = useState<NotesOverlayRequest>();
  // The "⋯" menu beside the heading gets stable props, so a word hover never re-renders it.
  const onChapterNote = useCallback(
    () => setNotesRequest({ passage: { kind: "chapter" }, write: true, filter: "chapter" }),
    [],
  );
  const onChapterAi = useCallback(() => setAiRange({ fromVerse: 1 }), []);
  const chapterTracking = useMemo(
    () => (signedIn ? { value: tracking, onChange: setTracking } : undefined),
    [signedIn, tracking, setTracking],
  );
  // from 64rem to 80rem there are neither tabs nor a dock: the tools under the verses are chosen in the menu
  const { inlineTools, setInline } = side;
  const chapterTools = useMemo(
    () =>
      hasLeftColumn || layout.dock
        ? undefined
        : { inline: inlineTools, onChange: setInline, lxxAvailable, syntaxAvailable },
    [hasLeftColumn, layout.dock, inlineTools, setInline, lxxAvailable, syntaxAvailable],
  );
  /** last verse note action, so a shift-click on a second verse's action makes it a range */
  const lastVerseDraft = useRef<number>(undefined);
  /** The overlay at a note: its passage is the marker's anchor (verse markers: the verse). */
  function openNote(id: string, passage?: NoteTarget) {
    const note = notes.data?.find((n) => n.id === id);
    setNotesRequest({
      passage: passage ?? (note ? noteTarget(note) : { kind: "chapter" }),
      noteId: id,
    });
  }
  /** The overlay in write mode for a new note at `target`. */
  function startNote(target: NoteTarget) {
    setNotesRequest({
      passage: target,
      write: true,
      filter: target.kind === "chapter" ? "chapter" : "passage",
    });
  }
  const renderMarker = (
    list: Note[] | undefined,
    passage: NoteTarget | undefined,
    label: (count: number, first: Note) => string,
  ) => {
    const first = list?.[0];
    if (!list || !first) return null;
    return (
      <NoteMarker
        label={label(list.length, first)}
        count={list.length}
        own={list.some((n) => n.isOwn)}
        onClick={() => openNote(first.id, passage)}
      />
    );
  };
  const markerFor = (key: number | "chapter", label: (count: number) => string) =>
    renderMarker(
      noteMarkers.byVerse.get(key),
      key === "chapter" ? { kind: "chapter" } : { kind: "verse", verse: key },
      label,
    );

  function startVerseNote(verse: number, extend: boolean) {
    // shift-click on a second verse's note action turns the last verse note action into a range
    const from = lastVerseDraft.current;
    lastVerseDraft.current = verse;
    if (extend && from !== undefined && from !== verse) {
      startNote({ kind: "verses", verse: Math.min(from, verse), endVerse: Math.max(from, verse) });
      return;
    }
    startNote({ kind: "verse", verse });
  }

  // Word selection for notes (roadmap 0023.2f): mouse drag or click, shift-click; touch: long-press, then tap the last word.
  const [selection, setSelection] = useState<WordSelection>();
  const [dragging, setDragging] = useState(false);
  /** Own drifted note being re-anchored: the next selection's action moves it there. */
  const [reanchor, setReanchor] = useState<Note>();
  const updateNote = useUpdateNote();
  const dragFrom = useRef<WordPoint>(undefined);
  const dragged = useRef(false);
  const lastClicked = useRef<WordPoint>(undefined);
  /** a drag swallows the next word click, a long press only the click on the pressed word */
  const suppressClick = useRef<{ until: number; point?: WordPoint }>({ until: 0 });
  const longPress = useRef<{
    timer?: ReturnType<typeof setTimeout>;
    x: number;
    y: number;
    /** the word whose long press marked it */
    fired?: WordPoint;
    /** the last press on a word was a touch */
    touch: boolean;
  }>({ x: 0, y: 0, touch: false });
  useEffect(() => {
    const press = longPress.current;
    function onUp() {
      clearTimeout(press.timer);
      if (dragged.current || press.fired) {
        suppressClick.current = { until: Date.now() + CLICK_SUPPRESS_MS, point: press.fired };
      }
      press.fired = undefined;
      dragFrom.current = undefined;
      dragged.current = false;
      setDragging(false);
    }
    window.addEventListener("pointerup", onUp);
    window.addEventListener("pointercancel", onUp);
    return () => {
      window.removeEventListener("pointerup", onUp);
      window.removeEventListener("pointercancel", onUp);
      clearTimeout(press.timer);
    };
  }, []);
  // a press outside the words and the selection action clears the selection
  useEffect(() => {
    if (!selection) return;
    function onDown(event: PointerEvent) {
      if (
        event.target instanceof Element &&
        event.target.closest("[data-word-trigger], [data-note-selection]")
      ) {
        return;
      }
      setSelection(undefined);
    }
    window.addEventListener("pointerdown", onDown);
    return () => window.removeEventListener("pointerdown", onDown);
  }, [selection]);

  // Link mode of the TSK panel: the notes selection is off meanwhile, the words of the verse are drop targets. The TSK
  // shows its switch in a side column, in the head above the verses (64–80rem) and on the tab Verweise of the study sheet.
  const subscribeSheetAndWords = useCallback(
    (listener: () => void) => {
      const offSheet = sheet.subscribe(listener);
      const offWords = words.subscribe(listener);
      return () => {
        offSheet();
        offWords();
      };
    },
    [sheet, words],
  );
  const sheetShowsTsk = useSyncExternalStore(subscribeSheetAndWords, () => {
    if (!signedIn || !layout.dock) return false;
    const state = sheet.snapshot();
    return state.tab === "tsk" && (state.docked || words.selected() !== undefined);
  });
  const tskLinkable =
    showTsk || sheetShowsTsk || (!hasLeftColumn && !layout.dock && side.tskInline);
  const link = useTskLinkMode(signedIn && tskLinkable, ref, referencesByVerse);
  const { on: linkMode, selection: linkSelection, verseLink, reset: resetLink } = link;
  useEffect(() => {
    if (linkMode) setSelection(undefined);
  }, [linkMode]);
  const { onlyHighlighted, tskCurate, tskEditMode, onHoverReference } = side;
  const tskTools = useMemo<TskTools>(
    () => ({
      onlyHighlighted,
      showHidden: tskCurate,
      editable: signedIn && tskEditMode,
      suggest: signedIn && !canRevise,
      link: verseLink,
      onHoverReference,
    }),
    [onlyHighlighted, tskCurate, signedIn, tskEditMode, canRevise, verseLink, onHoverReference],
  );

  function wordPointerDown(event: ReactPointerEvent, point: WordPoint) {
    // the press opens the detail or starts a drag: the hover card is in the way
    words.hover(undefined);
    // link mode: no note selection (drag, long press), the words are drop targets
    if (linkMode) return;
    longPress.current.touch = event.pointerType === "touch";
    if (event.pointerType === "touch") {
      const press = longPress.current;
      clearTimeout(press.timer);
      press.x = event.clientX;
      press.y = event.clientY;
      press.fired = undefined;
      press.timer = setTimeout(() => {
        press.fired = point;
        words.close();
        setSelection({ anchor: point, focus: point, pending: true });
      }, LONG_PRESS_MS);
      return;
    }
    if (event.button !== 0 || event.shiftKey) return;
    dragFrom.current = point;
    dragged.current = false;
  }
  function wordPointerMove(event: ReactPointerEvent) {
    if (event.pointerType !== "touch") return;
    const press = longPress.current;
    const moved = Math.abs(event.clientX - press.x) + Math.abs(event.clientY - press.y);
    if (moved > LONG_PRESS_SLOP) clearTimeout(press.timer);
  }
  function wordPointerEnter(event: ReactPointerEvent, point: WordPoint) {
    const from = dragFrom.current;
    if (linkMode) return;
    if (!from || event.pointerType === "touch" || (event.buttons & 1) === 0) return;
    if (!dragged.current && from.verse === point.verse && from.index === point.index) return;
    if (!dragged.current) {
      dragged.current = true;
      setDragging(true);
      words.close();
    }
    window.getSelection()?.removeAllRanges();
    setSelection({ anchor: from, focus: point });
  }
  function wordClick(event: ReactMouseEvent<HTMLElement>, point: WordPoint, word: WordToken) {
    const suppress = suppressClick.current;
    if (
      Date.now() < suppress.until &&
      (!suppress.point ||
        (suppress.point.verse === point.verse && suppress.point.index === point.index))
    ) {
      return;
    }
    if (linkMode) {
      // tap / Enter with a selection places it on a word of its verse; without one the word detail opens
      if (linkSelection) {
        link.place(point, word, event.shiftKey);
        return;
      }
      toggleWord(wordKey(word), event);
      return;
    }
    if (selection?.pending) {
      setSelection({ anchor: selection.anchor, focus: point });
      return;
    }
    const from = lastClicked.current;
    if (event.shiftKey && from) {
      words.close();
      setSelection({ anchor: from, focus: point });
      return;
    }
    lastClicked.current = point;
    if (reanchor) {
      setSelection({ anchor: point, focus: point });
      return;
    }
    setSelection(undefined);
    toggleWord(wordKey(word), event);
  }

  const selected = useMemo(() => {
    if (!selection || !verses.data) return undefined;
    const target = selectionTarget(selection, verses.data);
    return target && { target, end: selectionRange(selection).end };
  }, [selection, verses.data]);
  function actOnSelection(target: NoteTarget) {
    if (!ref) return;
    const note = reanchor;
    if (note) {
      updateNote.mutate(
        {
          id: note.id,
          bodyMarkdown: note.bodyMarkdown,
          anchor: anchorFor(ref.bookId, ref.chapter, target),
        },
        {
          onSuccess: () => {
            setReanchor(undefined);
            setSelection(undefined);
            openNote(note.id);
          },
        },
      );
      return;
    }
    setSelection(undefined);
    startNote(target);
  }
  function startReanchor(note: Note) {
    updateNote.reset();
    setSelection(undefined);
    setReanchor(note);
    setNotesRequest(undefined);
  }

  function openEditor(verse: number, trigger: HTMLElement | null) {
    saveMapping.reset();
    editTriggerRef.current = trigger;
    words.close();
    setVerseView("align");
    setEditingVerse(verse);
  }

  /** Eye icon: original text first, a second click opens the mapping, a third closes; Ctrl/Cmd+click jumps to the mapping. */
  function cycleVerse(verse: number, trigger: HTMLElement, direct: boolean) {
    if (editingVerse !== verse) {
      if (direct) {
        openEditor(verse, trigger);
        return;
      }
      saveMapping.reset();
      editTriggerRef.current = trigger;
      words.close();
      setVerseView("original");
      setEditingVerse(verse);
      return;
    }
    if (verseView === "original") {
      setVerseView("align");
      return;
    }
    closeEditor();
  }

  /** Pen icon: opens or closes the revision panel of the verse. */
  function toggleRevision(verse: number, trigger: HTMLElement) {
    if (reviseVerse === verse) {
      closeRevision();
      return;
    }
    revisionTriggerRef.current = trigger;
    words.close();
    setReviseVerse(verse);
  }

  function closeRevision() {
    setReviseVerse(undefined);
    revisionTriggerRef.current?.focus();
  }

  function closeEditor() {
    setEditingVerse(undefined);
    saveMapping.reset();
    editTriggerRef.current?.focus();
  }

  function saveError(): MappingSaveError | null {
    if (!saveMapping.isError) return null;
    const status = saveMapping.error instanceof ApiError ? saveMapping.error.status : 0;
    if (status === 400) return "validation";
    return status === 403 ? "forbidden" : "failed";
  }

  /** The word takes the focus back without counting as hovered. */
  const restoringFocus = useRef(false);
  function focusWord(key: string) {
    restoringFocus.current = true;
    wordElement(key)?.focus({ preventScroll: true });
    restoringFocus.current = false;
  }
  function hoverWord(event: ReactMouseEvent | ReactFocusEvent, key: string) {
    if (event.type === "focus") {
      // after a click the focus says nothing: only the keyboard focus counts as hovering
      if (restoringFocus.current || !event.currentTarget.matches(":focus-visible")) return;
    } else if (longPress.current.touch || ("buttons" in event && event.buttons !== 0)) {
      return;
    }
    words.hover(key);
  }

  /** The detail was opened with Enter or by a screen reader: it takes the focus. */
  const detailTakesFocus = useRef(false);
  function toggleWord(key: string, event: ReactMouseEvent) {
    words.toggle(key);
    detailTakesFocus.current = event.detail === 0 && words.selected()?.key === key;
  }
  function stepWord(step: -1 | 1) {
    const next = words.neighbour(step);
    if (!next) return;
    const onWord = document.activeElement?.closest("[data-word-trigger]");
    words.select(next.key);
    if (onWord) focusWord(next.key);
  }
  function closeWord() {
    const key = words.selected()?.key;
    const { tab } = sheet.snapshot();
    // a sheet of the dock gives the focus back to its dock button, if the focus was in the sheet
    const inSheet = document.activeElement?.closest("[data-study-sheet]") != null;
    words.close();
    sheet.close();
    if (key !== undefined) focusWord(key);
    else if (inSheet) {
      const dockTool = tab === "lxx" ? "original" : tab;
      document.querySelector<HTMLElement>(`.study-dock [data-tool="${dockTool}"]`)?.focus();
    }
  }
  /** The verse before or after in the study sheet; the sheet stays up and the verse is scrolled above it. */
  function stepVerse(step: -1 | 1) {
    const verse = activeVerse.neighbour(step);
    if (verse === undefined) return;
    sheet.dock();
    words.close();
    activeVerse.select(verse);
    const element = document.getElementById(`v${verse}`);
    if (element) revealWord(element);
  }
  const detailActions = useStableCallbacks({
    close: closeWord,
    stepVerse,
    step: stepWord,
    note: (verse: number) => startVerseNote(verse, false),
    editMapping: (word: ReaderWordRef) => openEditor(word.verse, wordElement(word.key)),
  });
  const { selectOriginal, selectVerse, openRefs, nextTool, clearLinkSelection } =
    useStableCallbacks({
      clearLinkSelection: link.clearSelection,
      nextTool: nextMode,
      /** A tap on the compact references under a verse: that verse becomes the active one, below 64rem the sheet opens on the tool. */
      openRefs: (tool: PaneTool, verse: number) => {
        words.close();
        activeVerse.select(verse);
        if (!layout.dock) return;
        sheet.open(tool);
        requestAnimationFrame(() => {
          const row = document.getElementById(`v${verse}`);
          if (row) revealWord(row);
        });
      },
      /** Choosing a verse closes the word, which would cover its study data. */
      selectVerse: (verse: number) => {
        words.close();
        activeVerse.select(verse);
      },
      /** A click on an original word opens the German word it is mapped to; without a mapping nothing happens. */
      selectOriginal: (id: number, event: ReactMouseEvent) => {
        const key = words.germanKeyOf(id);
        if (key === undefined) return;
        setSelection(undefined);
        toggleWord(key, event);
      },
    });
  const wordEvents = useStableCallbacks({
    click: wordClick,
    pointerDown: wordPointerDown,
    pointerMove: wordPointerMove,
    pointerEnter: wordPointerEnter,
    hover: hoverWord,
    unhover: () => words.hover(undefined),
    contextMenu: (event: ReactMouseEvent) => {
      // a long press marks the word instead of opening the system menu
      if (longPress.current.touch) event.preventDefault();
    },
    dragOver: link.dragOver,
    dragLeave: link.dragLeave,
    drop: link.drop,
  });

  const prev = books && ref ? adjacentChapter(books, ref, -1) : null;
  const next = books && ref ? adjacentChapter(books, ref, 1) : null;
  const prevPath = prev ? chapterPath(prev) : null;
  const nextPath = next ? chapterPath(next) : null;

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (event.defaultPrevented) return;
      if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
      const checkbox = event.target instanceof HTMLInputElement && event.target.type === "checkbox";
      if (isTypingTarget(event.target) && !checkbox) return;
      // the mapping editor and open menus (version, "⋯") keep their keys
      if (
        event.target instanceof Element &&
        event.target.closest('[data-mapping-editor], [role="menu"]')
      ) {
        return;
      }
      // a modal (notes overlay, search, dialogs) owns the keyboard
      if (document.querySelector("dialog[open]")) return;
      if (event.key === "Escape" && (words.selected() || sheet.snapshot().docked)) {
        event.preventDefault();
        detailActions.close();
        return;
      }
      if (event.key === "Escape" && linkSelection) {
        clearLinkSelection();
        return;
      }
      if (event.key === "Escape" && (selection || reanchor)) {
        if (selection) setSelection(undefined);
        else setReanchor(undefined);
        return;
      }
      if (event.key === "g") {
        nextTool();
        return;
      }
      // N: notes of the selected words, else of the chapter
      if (event.key === "n") {
        event.preventDefault();
        const target = selected?.target;
        setNotesRequest(
          target ? { passage: target } : { passage: { kind: "chapter" }, filter: "chapter" },
        );
        return;
      }
      if (words.selected()) {
        if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
        event.preventDefault();
        detailActions.step(event.key === "ArrowLeft" ? -1 : 1);
        return;
      }
      if (event.key === "ArrowLeft" && prevPath) navigate(prevPath);
      if (event.key === "ArrowRight" && nextPath) navigate(nextPath);
    }
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [
    prevPath,
    nextPath,
    navigate,
    words,
    sheet,
    detailActions,
    nextTool,
    clearLinkSelection,
    selection,
    selected,
    reanchor,
    linkSelection,
  ]);

  const bookId = ref?.bookId;
  const chapterNumber = ref?.chapter;
  // biome-ignore lint/correctness/useExhaustiveDependencies: closing on every chapter change is the point
  useEffect(() => {
    words.close();
    sheet.close();
    words.hoverOriginals([]);
    setEditingVerse(undefined);
    setReviseVerse(undefined);
    setNotesRequest(undefined);
    lastVerseDraft.current = undefined;
    setSelection(undefined);
    setReanchor(undefined);
    lastClicked.current = undefined;
    resetLink();
  }, [bookId, chapterNumber]);

  const testament = books?.find((b) => b.id === bookId)?.testament;
  const trackedChapter = useRef("");
  useEffect(() => {
    const key = `${bookId}:${chapterNumber}`;
    if (!testament || trackedChapter.current === key) return;
    trackedChapter.current = key;
    track("chapter-open", { testament });
  }, [bookId, chapterNumber, testament]);

  useEffect(() => {
    if (verses.isSuccess && next) {
      void queryClient.prefetchQuery(chapterWordsQuery(next.bookId, next.chapter, reader.level));
    }
  }, [verses.isSuccess, next, queryClient, reader.level]);

  const hash = location.hash;
  useEffect(() => {
    if (!verses.isSuccess || !hash.startsWith("#v")) return;
    document.getElementById(hash.slice(1))?.scrollIntoView();
  }, [verses.isSuccess, hash]);
  // `?v=1-5,7,9-10` (deep link from a reference) marks those verses; the hash scrolls to the first one
  const passageVerses = useMemo(
    () => parseVerseSelection(new URLSearchParams(location.search).get("v")),
    [location.search],
  );

  // `?note=<id>` (link from "Meine Notizen") opens the notes overlay at that note once per chapter visit; the hash scrolls to its verse
  const noteParam = new URLSearchParams(location.search).get("note");
  const openedNoteKey = useRef<string | undefined>(undefined);
  const noteLoaded = notes.isSuccess;
  const noteKnown = noteParam !== null && (notes.data ?? []).some((n) => n.id === noteParam);
  // biome-ignore lint/correctness/useExhaustiveDependencies: openNote only sets local state
  useEffect(() => {
    if (!noteParam || !noteLoaded || !noteKnown) return;
    const key = `${bookId}:${chapterNumber}:${noteParam}`;
    if (openedNoteKey.current === key) return;
    openedNoteKey.current = key;
    openNote(noteParam);
  }, [noteParam, noteLoaded, noteKnown, bookId, chapterNumber]);

  // `?map=<verse>` (data-quality jump) opens the mapping editor of that verse once per chapter visit
  const mapParam = new URLSearchParams(location.search).get("map");
  const mapVerse = mapParam && /^\d+$/.test(mapParam) ? Number(mapParam) : undefined;
  // `?revise=<level>` (revision overview jump) switches the reader to that level before the verse opens
  const reviseParam = new URLSearchParams(location.search).get("revise");
  const reviseLevel = reviseParam && /^\d+$/.test(reviseParam) ? Number(reviseParam) : undefined;
  const reviseKnown =
    reviseLevel !== undefined && reader.levels.some((l) => l.level === reviseLevel);
  const openedMapKey = useRef<string | undefined>(undefined);
  const { setLevel: setReaderLevel } = reader;
  useEffect(() => {
    if (reviseKnown && reviseLevel !== reader.level) setReaderLevel(reviseLevel);
  }, [reviseKnown, reviseLevel, reader.level, setReaderLevel]);
  // biome-ignore lint/correctness/useExhaustiveDependencies: openEditor only resets local state
  useEffect(() => {
    if (!verses.isSuccess || mapVerse === undefined) return;
    if (reviseKnown && reviseLevel !== reader.level) return; // wait for the chapter at that level
    const key = `${bookId}:${chapterNumber}:${mapVerse}`;
    if (openedMapKey.current === key || !verses.data.some((v) => v.verse === mapVerse)) return;
    openedMapKey.current = key;
    openEditor(mapVerse, null);
  }, [
    verses.isSuccess,
    verses.data,
    bookId,
    chapterNumber,
    mapVerse,
    reviseKnown,
    reviseLevel,
    reader.level,
  ]);

  if (structure.isError) {
    return (
      <div role="alert" className="flex flex-wrap items-center gap-4">
        <p>{t("bible.structureError")}</p>
        <Button variant="secondary" onClick={() => structure.refetch()}>
          {t("bible.retry")}
        </Button>
      </div>
    );
  }

  if (!books) {
    return <p className="text-fg-muted">{t("bible.chapter.loading")}</p>;
  }

  if (!ref) {
    return (
      <>
        <BookChapterPicker books={books} placement="header" />
        <h1 className="mt-6 font-scripture text-3xl font-semibold">
          {t("bible.chapter.notFound")}
        </h1>
        <Link to="/bible" className="mt-4 inline-block text-accent underline">
          {t("bible.chapter.toOverview")}
        </Link>
      </>
    );
  }

  const book = books.find((b) => b.id === ref.bookId) as BibleStructureBook;
  const language = i18n.language;
  const reference = (r: ChapterRef) => {
    const target = books.find((b) => b.id === r.bookId) as BibleStructureBook;
    return `${bookName(target, language)} ${r.chapter}`;
  };
  const title = `${reference(ref)} – ${t("app.name")}`;
  /** Previous / next chapter with a hit of the marked search, when the book is known. */
  const hitChapter = (direction: "previous" | "next"): ChapterRef | undefined => {
    const target = hitNeighbours.data?.[direction];
    return target && books.some((b) => b.id === target.bibleBookId)
      ? { bookId: target.bibleBookId, chapter: target.chapter }
      : undefined;
  };
  /** The word belongs to what is hovered in the eye panel or to a hovered reference with word links. */
  const isLinked = (verse: number, word: WordToken) =>
    (pillWords?.verse === verse && hasPosition(pillWords, word)) ||
    (hasWordDetail(word) && linked.german.has(word.revisionWordId ?? word.id));
  const isSearchHit = (verse: number, word: WordToken) =>
    (word.basePosition !== undefined &&
      searchMarks.german.get(verse)?.has(word.basePosition) === true) ||
    (word.revisionWordId !== undefined &&
      word.position !== undefined &&
      searchMarks.revisedGerman.get(verse)?.has(word.position) === true);
  const previousHit = hitChapter("previous");
  const nextHit = hitChapter("next");
  const revisedLabel = (level: number) =>
    t("bible.revision.revisedMark", {
      level: reader.levels.find((l) => l.level === level)?.name ?? level,
    });

  const toolHead = (tool: StudyTool) => (
    <StudyToolHead
      tool={tool}
      variant={hasLeftColumn ? "column" : "inline"}
      side={side}
      bookId={ref.bookId}
      signedIn={signedIn}
      canRevise={canRevise}
      // shows the effective state: on while Ctrl is held or a selection is pending
      linkMode={{ checked: linkMode, onChange: link.setOn }}
    />
  );
  const pane = (tool: PaneTool, inSheet = false) => (
    <VerseStudyPane
      tool={tool}
      activeVerse={activeVerse}
      words={words}
      bookId={ref.bookId}
      chapter={ref.chapter}
      level={reader.level}
      chapterLabel={reference(ref)}
      books={books}
      ready={side.isReady(tool)}
      referencesByVerse={referencesByVerse}
      tsk={tskTools}
      linkSelection={linkSelection}
      similarByVerse={side.similarByVerse}
      onHoverSimilar={side.onHoverSimilar}
      onNote={detailActions.note}
      inSheet={inSheet}
    />
  );
  /** What the study sheet shows for a tool: its head with the options and status, then the content for the verse. */
  const renderSheetTool = (tool: StudyTool, verse: number, inPlace = false) => (
    <>
      {!inPlace && (
        <>
          <Switch
            checked={side.inlineTools.includes(tool)}
            onCheckedChange={(on) => side.setInline(tool, on)}
            className="self-start"
          >
            {t("bible.inline.show")}
          </Switch>
          {toolHead(tool)}
        </>
      )}
      {isPaneTool(tool)
        ? pane(tool, true)
        : side.isReady(tool) && (
            <VerseSide
              mode={tool}
              verse={verse}
              bookId={ref.bookId}
              chapter={ref.chapter}
              reference={`${reference(ref)},${verse}`}
              books={books}
              words={words}
              original={side.originalsByVerse.get(verse)}
              language={side.originals.data?.language ?? "greek"}
              lexicon={side.originals.data?.lexicon}
              onSelectOriginal={selectOriginal}
              searchIds={searchMarks.original.get(verse) ?? NO_IDS}
              edition={side.greekEdition}
              syntax={side.syntaxByVerse.get(verse)}
              syntaxStore={side.syntaxStore}
              onSyntaxNavigate={side.onSyntaxNavigate}
              lxx={side.lxxByVerse.get(verse)}
              lxxForm={side.lxxForm}
              onHoverLxxWord={side.onHoverLxxWord}
            />
          )}
    </>
  );
  const { rowTools, rightMode } = side;
  const heads = side.inlineTools.filter((tool) => !layout.dock || side.statusOf(tool) === "error");
  const showLinkHint = linkMode && (linkSelection || link.pending || link.error || link.proposed);

  return (
    <StudyToolContext value={renderSheetTool}>
      <title>{title}</title>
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
      </HeaderSlot>
      {(hasLeftColumn || layout.right.length > 0) && (
        <HeaderSlot slot="tools">
          {hasLeftColumn && (
            <Button
              variant="ghost"
              size="sm"
              aria-pressed={sideMode !== "off"}
              aria-label={t("bible.sidePanel.toggleLeft")}
              title={t("bible.sidePanel.toggleLeft")}
              onClick={() => side.toggleColumn("left")}
            >
              <Icon name="columnLeft" size="md" />
            </Button>
          )}
          {layout.right.length > 0 && (
            <Button
              variant="ghost"
              size="sm"
              aria-pressed={rightMode !== undefined}
              aria-label={t("bible.sidePanel.toggleRight")}
              title={t("bible.sidePanel.toggleRight")}
              onClick={() => side.toggleColumn("right")}
            >
              <Icon name="columnRight" size="md" />
            </Button>
          )}
        </HeaderSlot>
      )}
      <ReaderColumns
        ref={colRef}
        columns={side.columns}
        title={
          <header className="flex items-center justify-center gap-1">
            <h1 className="text-center font-scripture text-3xl font-semibold md:text-4xl">
              {reference(ref)}
            </h1>
            {markerFor("chapter", (count) =>
              t("notes.markerChapter", { count, reference: reference(ref) }),
            )}
            <ChapterMenu
              onNote={onChapterNote}
              tracking={chapterTracking}
              onAiRedo={canRevise ? onChapterAi : undefined}
              tools={chapterTools}
            />
          </header>
        }
        strip={
          markQuery !== "" || showLinkHint ? (
            <>
              {markQuery !== "" && (
                <div className="flex justify-center py-1">
                  <SearchMarkBar
                    query={markQuery}
                    status={markStatus}
                    count={chapterMatches.data?.total}
                    previous={previousHit && reference(previousHit)}
                    next={nextHit && reference(nextHit)}
                    onNavigate={(direction) => {
                      const target = direction === "previous" ? previousHit : nextHit;
                      if (target) navigate(chapterPath(target));
                    }}
                    onOpen={() => setSearchOpen(true)}
                    onOff={() => setSearchMark(false)}
                  />
                </div>
              )}
              {showLinkHint && (
                <TskLinkHint
                  selection={
                    linkSelection && {
                      verse: linkSelection.verse,
                      count: linkSelection.keys.length,
                    }
                  }
                  proposed={link.proposed}
                  pending={link.pending}
                  error={link.error}
                  onCancel={link.cancel}
                />
              )}
            </>
          ) : undefined
        }
        left={
          hasLeftColumn && sideMode !== "off"
            ? {
                tools: side.leftTools,
                active: sideMode,
                onChange: changeSideMode,
                children: toolHead(sideMode),
                pane: sideMode === "similar" && pane(sideMode),
              }
            : undefined
        }
        right={
          rightMode && {
            tools: layout.right,
            active: rightMode,
            onChange: (tool) => isPaneTool(tool) && side.setRightTool(tool),
            children: toolHead(rightMode),
            pane: rightMode === "similar" && pane(rightMode),
          }
        }
        overlay={
          <WordDetailPanel
            id={detailId}
            store={words}
            placement={layout.flyout}
            chapterLabel={reference(ref)}
            actions={detailActions}
            canEditMapping={signedIn}
            takesFocus={detailTakesFocus}
            sheet={sheet}
            activeVerse={activeVerse}
            lxxAvailable={lxxAvailable}
            syntaxAvailable={syntaxAvailable}
          />
        }
      >
        {aiRange && (
          <AgentRunDialog
            open
            onClose={() => setAiRange(undefined)}
            bookName={bookName(book, language)}
            initial={{
              book: ref.bookId,
              fromChapter: ref.chapter,
              fromVerse: aiRange.fromVerse,
              toChapter: ref.chapter,
              toVerse: aiRange.toVerse,
            }}
          />
        )}
        {/* options and status of the tools under the verses: from 64rem here, below it only a failed one (the sheet has the rest) */}
        {!hasLeftColumn && heads.length > 0 && (
          <div className="flex flex-wrap items-start gap-x-6 gap-y-3">
            {heads.map((tool) => (
              <Fragment key={tool}>{toolHead(tool)}</Fragment>
            ))}
          </div>
        )}
        {reanchor && (
          <div
            role="status"
            className="mt-4 flex flex-wrap items-center gap-2 rounded-md border border-accent bg-surface p-2 font-sans text-sm"
          >
            <span>
              {t("notes.reanchorPrompt", {
                anchor: `${reference(ref)},${noteVerse(reanchor) ?? ""}`,
              })}
            </span>
            {updateNote.isError && (
              <span role="alert">
                {describeApiError(updateNote.error, t("notes.reanchorError"))}
              </span>
            )}
            <Button variant="ghost" size="sm" onClick={() => setReanchor(undefined)}>
              {t("notes.cancel")}
            </Button>
          </div>
        )}
        {reading && verseNumbers.length > 0 && (
          <ChapterReadingStatus
            reading={reading}
            verses={verseNumbers}
            nextPath={nextPath ?? undefined}
            nextLabel={next ? reference(next) : undefined}
          />
        )}
        <article
          {...paint}
          lang="de"
          aria-busy={verses.isLoading}
          className={`reader-text mt-2 font-scripture md:mt-6 text-lg leading-relaxed md:text-xl laptop:text-2xl ${dragging ? "select-none" : ""}`}
        >
          {verses.isLoading && <p className="text-fg-muted">{t("bible.chapter.loading")}</p>}
          {verses.isError && (
            <div role="alert" className="flex flex-wrap items-center gap-4">
              <p>{t("bible.chapter.error")}</p>
              <Button variant="secondary" onClick={() => verses.refetch()}>
                {t("bible.retry")}
              </Button>
            </div>
          )}
          {verses.isSuccess && verses.data.length === 0 && noText && (
            <EmptyState>
              <p role="status">{t("bible.noText.message")}</p>
              {isAdmin(auth.user) && (
                <Link to="/edit/setup" className="text-accent underline">
                  {t("bible.noText.setupLink")}
                </Link>
              )}
            </EmptyState>
          )}
          {verses.isSuccess && verses.data.length === 0 && !noText && (
            <p className="text-fg-muted">{t("bible.chapter.empty")}</p>
          )}
          {verses.isSuccess &&
            verses.data.map((v) => {
              const editing = editingVerse === v.verse;
              const revising = reviseVerse === v.verse;
              const bracket = noteMarkers.ranges.find(
                (r) => r.start <= v.verse && v.verse <= r.end,
              );
              return (
                <VerseRow
                  key={v.verse}
                  store={activeVerse}
                  verse={v.verse}
                  inPassage={passageVerses.has(v.verse)}
                  revisedLabel={v.revised && revisedLabel(v.revised.level)}
                >
                  {bracket && (
                    <span
                      aria-hidden="true"
                      data-note-bracket={
                        v.verse === bracket.start
                          ? "start"
                          : v.verse === bracket.end
                            ? "end"
                            : "mid"
                      }
                      className={`pointer-events-none absolute -left-6 hidden w-1.5 border-l-2 laptop:block ${bracket.own ? "border-accent" : "border-note-other"} ${v.verse === bracket.start ? "top-1 rounded-tl-sm border-t-2" : "top-0"} ${v.verse === bracket.end ? "bottom-1 rounded-bl-sm border-b-2" : "-bottom-2"}`}
                    />
                  )}
                  <div className="verse-main">
                    <p className={VERSE_NUMBER_GUTTER}>
                      {reading ? (
                        <ReadingVerseNumber store={reading.store} verse={v.verse} />
                      ) : (
                        <VerseNumber store={activeVerse} verse={v.verse} onSelect={selectVerse} />
                      )}
                      {markerFor(v.verse, (count) =>
                        t("notes.markerVerse", { count, verse: v.verse }),
                      )}
                      {v.words.map((word, index) => {
                        const key = wordKey(word);
                        const point = { verse: v.verse, index };
                        const dropTarget =
                          link.targetVerse === v.verse && word.basePosition !== undefined;
                        const pageMark: PageMark | undefined =
                          dropTarget && link.isDropHover(point)
                            ? "drop"
                            : isWordSelected(selection, point)
                              ? "note"
                              : isLinked(v.verse, word)
                                ? "linked"
                                : isSearchHit(v.verse, word)
                                  ? "search"
                                  : undefined;
                        const actionHere =
                          selected &&
                          selected.end.verse === v.verse &&
                          selected.end.index === index;
                        return (
                          <Fragment key={key}>
                            <ReaderWord
                              store={words}
                              events={wordEvents}
                              word={word}
                              verse={v.verse}
                              index={index}
                              pageMark={pageMark}
                              carriesLink={hasPosition(tskLinkedWords.get(v.verse), word)}
                              dropTarget={dropTarget}
                              detailId={detailId}
                            />
                            {renderMarker(noteMarkers.byWord.get(key), undefined, (count, first) =>
                              t("notes.markerWords", {
                                count,
                                quote: first.anchor.quotedText ?? word.text,
                              }),
                            )}
                            {actionHere && (
                              <NoteSelectionAction
                                target={selected.target}
                                reanchoring={reanchor !== undefined}
                                pending={selection?.pending === true}
                                onAct={actOnSelection}
                                onCancel={() => setSelection(undefined)}
                              />
                            )}{" "}
                          </Fragment>
                        );
                      })}
                      <VerseActions
                        verse={v.verse}
                        activeVerse={activeVerse}
                        onSelect={selectVerse}
                        editing={editing}
                        view={verseView}
                        canRevise={canRevise}
                        revising={revising}
                        onNote={startVerseNote}
                        onCycle={cycleVerse}
                        onRevise={toggleRevision}
                        reading={reading?.store}
                      />
                    </p>
                    {editing && (
                      <div id={`mapping-v${v.verse}`}>
                        {mapping.isLoading && (
                          <p role="status" className="mt-3 font-sans text-sm text-fg-muted">
                            {t("bible.mapping.loading")}
                          </p>
                        )}
                        {mapping.isError && (
                          <div
                            role="alert"
                            className="mt-3 flex flex-wrap items-center gap-4 font-sans text-sm"
                          >
                            <p>{t("bible.mapping.loadError")}</p>
                            <Button variant="secondary" size="sm" onClick={() => mapping.refetch()}>
                              {t("bible.retry")}
                            </Button>
                            <Button variant="ghost" size="sm" onClick={closeEditor}>
                              {t("bible.mapping.actions.close")}
                            </Button>
                          </div>
                        )}
                        {mappingData && verseView === "original" && (
                          <OriginalVerse
                            data={mappingData}
                            reference={`${reference(ref)},${v.verse}`}
                            linkedIds={linked.original}
                            searchIds={searchMarks.original.get(v.verse)}
                            onHoverWord={setHoveredOriginalId}
                            showLemma={showLemma}
                            onToggleLemma={() => setShowLemma(!showLemma)}
                            showStrongs={showStrongs}
                            showMorphology={showMorphology}
                            onToggleStrongs={() => setShowStrongs(!showStrongs)}
                            onToggleMorphology={() => setShowMorphology(!showMorphology)}
                          />
                        )}
                        {mappingData && verseView === "original" && !side.tskInline && !showTsk && (
                          <EyeCrossReferences
                            references={referencesByVerse.get(v.verse)}
                            loading={crossReferences.isPending}
                            books={books}
                            preview={{
                              bookId: ref.bookId,
                              chapter: ref.chapter,
                              verse: v.verse,
                              level: reader.level,
                            }}
                          />
                        )}
                        {mappingData && verseView === "align" && (
                          <ReaderWide>
                            <MappingEditor
                              data={mappingData}
                              review={reviewWords}
                              reference={`${reference(ref)},${v.verse}`}
                              saving={saveMapping.isPending}
                              saveError={saveError()}
                              saveErrorDetails={describeApiErrors(saveMapping.error)}
                              partsEditable={revisedId === undefined}
                              onAiRedo={
                                canRevise && revisedId === undefined
                                  ? () => setAiRange({ fromVerse: v.verse, toVerse: v.verse })
                                  : undefined
                              }
                              onCancel={closeEditor}
                              onSave={(links, { clearParts }) =>
                                revisedId !== undefined
                                  ? saveRevisionMapping.mutate(
                                      { id: revisedId, links },
                                      { onSuccess: closeEditor },
                                    )
                                  : saveBaseMapping.mutate(
                                      { ref: { ...ref, verse: v.verse }, links, clearParts },
                                      { onSuccess: closeEditor },
                                    )
                              }
                            />
                          </ReaderWide>
                        )}
                      </div>
                    )}
                    {revising && (
                      <div id={`revision-v${v.verse}`}>
                        <RevisionEditor
                          verseRef={{ ...ref, verse: v.verse }}
                          reference={`${reference(ref)},${v.verse}`}
                          onClose={closeRevision}
                        />
                      </div>
                    )}
                  </div>
                  {rowTools.map((tool) =>
                    tool === "tsk" && !layout.dock ? (
                      <VerseRefsRow
                        key={tool}
                        verse={v.verse}
                        bookId={ref.bookId}
                        chapter={ref.chapter}
                        level={reader.level}
                        side={rightMode === "tsk" ? "right" : undefined}
                        books={books}
                        words={words}
                        referencesByVerse={referencesByVerse}
                        tsk={tskTools}
                        linkKeys={linkSelection?.verse === v.verse ? linkSelection.keys : undefined}
                      />
                    ) : isPaneTool(tool) ? (
                      <VerseRefsCompact
                        key={tool}
                        tool={tool}
                        verse={v.verse}
                        books={books}
                        activeVerse={activeVerse}
                        references={tool === "tsk" ? referencesByVerse.get(v.verse) : undefined}
                        tsk={tskTools}
                        similar={tool === "similar" ? side.similarByVerse.get(v.verse) : undefined}
                        onOpen={openRefs}
                        inPlace={!layout.dock}
                      />
                    ) : (
                      <VerseSide
                        key={tool}
                        mode={tool}
                        verse={v.verse}
                        numbered={hasLeftColumn}
                        bookId={ref.bookId}
                        chapter={ref.chapter}
                        reference={`${reference(ref)},${v.verse}`}
                        books={books}
                        original={side.originalsByVerse.get(v.verse)}
                        language={side.originals.data?.language ?? "greek"}
                        lexicon={side.originals.data?.lexicon}
                        words={words}
                        onSelectOriginal={selectOriginal}
                        searchIds={searchMarks.original.get(v.verse) ?? NO_IDS}
                        edition={side.greekEdition}
                        syntax={side.syntaxByVerse.get(v.verse)}
                        syntaxStore={side.syntaxStore}
                        onSyntaxNavigate={side.onSyntaxNavigate}
                        lxx={side.lxxByVerse.get(v.verse)}
                        lxxForm={side.lxxForm}
                        onHoverLxxWord={side.onHoverLxxWord}
                      />
                    ),
                  )}
                </VerseRow>
              );
            })}
          {side.showSyntax && side.syntax.data && side.originals.data && (
            <div className="verse-row mt-2">
              <div className="verse-main" />
              <SyntaxFooter language={side.syntax.data.language} />
            </div>
          )}
        </article>
        <ChapterEndNav
          previous={prev ? { path: chapterPath(prev), label: reference(prev) } : undefined}
          next={next ? { path: chapterPath(next), label: reference(next) } : undefined}
        />
      </ReaderColumns>
      <WordHoverTip store={words} />
      <NotesOverlay
        request={notesRequest}
        onClose={() => setNotesRequest(undefined)}
        bookId={ref.bookId}
        chapter={ref.chapter}
        chapterLabel={reference(ref)}
        verses={verses.data}
        notes={notes.data ?? []}
        status={notes.status}
        onRetry={() => void notes.refetch()}
        signedIn={signedIn}
        showOthers={showOthers}
        onShowOthersChange={setShowOthers}
        onReanchor={signedIn ? startReanchor : undefined}
      />
      {layout.dock && (
        <ReaderDock
          previousPath={prevPath ?? undefined}
          previousLabel={prev ? reference(prev) : undefined}
          nextPath={nextPath ?? undefined}
          nextLabel={next ? reference(next) : undefined}
          store={sheet}
          inlineTools={side.inlineTools}
          syntaxAvailable={syntaxAvailable}
        />
      )}
    </StudyToolContext>
  );
}
