import { useQueryClient } from "@tanstack/react-query";
import {
  Fragment,
  type DragEvent as ReactDragEvent,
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
import { BibleChapterPicker } from "@/components/BibleChapterPicker";
import { Button } from "@/components/Button";
import { crossReferenceKey } from "@/components/CrossReferenceList";
import { EmptyState } from "@/components/EmptyState";
import { HeaderPickerBar } from "@/components/HeaderPickerBar";
import { Icon } from "@/components/Icon";
import { LevelSlider } from "@/components/LevelSlider";
import { MappingEditor, type MappingSaveError } from "@/components/MappingEditor";
import { NoteMarker } from "@/components/NoteMarker";
import { NotesOverlay, type NotesOverlayRequest, noteTarget } from "@/components/NotesOverlay";
import { OriginalVerse } from "@/components/OriginalVerse";
import { ReaderColumns } from "@/components/ReaderColumns";
import { ReaderWide } from "@/components/ReaderWide";
import { ReadingVerseNumber } from "@/components/ReadingVerseNumber";
import { RevisionEditor } from "@/components/RevisionEditor";
import { SearchMarkBar, type SearchMarkStatus } from "@/components/SearchMarkBar";
import { track, trackRevisionLevel } from "@/lib/analytics";
import { ApiError, describeApiError, describeApiErrors } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole, isAdmin } from "@/lib/auth/roles";
import { adjacentChapter, bookName, chapterPath, parseChapterParams } from "@/lib/bible/books";
import { DANIEL_BOOK_ID } from "@/lib/bible/lxx";
import {
  chapterWordsQuery,
  useBibleStructure,
  useChapterWords,
  useNoBibleText,
} from "@/lib/bible/queries";
import { wordElement } from "@/lib/bible/revealWord";
import { isProposal, useLinkTskWord, wordLinkRequest } from "@/lib/bible/tskCuration";
import type {
  BibleStructureBook,
  ChapterRef,
  CrossReference,
  VerseWords,
  WordToken,
} from "@/lib/bible/types";
import { useReaderLayout } from "@/lib/bible/useReaderLayout";
import { useSaveVerseMapping, useVerseMapping } from "@/lib/bible/verseMapping";
import {
  isVerseSearchQuery,
  useVerseChapterMatches,
  useVerseNeighbours,
} from "@/lib/bible/verseSearch";
import { parseVerseSelection } from "@/lib/bible/verseSelection";
import { hasWordDetail, type ReaderWordRef, WordSelectionStore } from "@/lib/bible/wordSelection";
import { wordKey } from "@/lib/bible/words";
import { anchorFor, type Note, type NoteTarget, noteEndVerse, noteVerse } from "@/lib/notes/api";
import { NOTE_ADD_ICON_PATHS } from "@/lib/notes/icon";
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
import { ChapterNavLink } from "./chapter/ChapterNavLink";
import { ChapterReadingStatus } from "./chapter/ChapterReadingStatus";
import { EyeCrossReferences } from "./chapter/EyeCrossReferences";
import { NoteSelectionAction } from "./chapter/NoteSelectionAction";
import { type PageMark, ReaderWord } from "./chapter/ReaderWord";
import { SidePanelModeToolbar } from "./chapter/SidePanelModeToolbar";
import { SidePanelRail } from "./chapter/SidePanelRail";
import { SyntaxFooter } from "./chapter/SyntaxFooter";
import { TskLinkHint } from "./chapter/TskLinkHint";
import { useChapterSidePanel } from "./chapter/useChapterSidePanel";
import { VerseActions } from "./chapter/VerseActions";
import { type VerseLinkMode, VerseSide } from "./chapter/VerseSide";
import { WordDetailPanel } from "./chapter/WordDetailPanel";
import { WordHoverTip } from "./chapter/WordHoverTip";

const NO_IDS: ReadonlySet<number> = new Set();

const NO_KEYS: ReadonlySet<string> = new Set();
const NO_VERSES: VerseWords[] = [];
/** Touch: holding a word this long marks it as the first word of a note selection. */
const LONG_PRESS_MS = 500;
/** A touch that moves further than this (px) is a scroll, not a long press. */
const LONG_PRESS_SLOP = 10;
/** After a drag or a long press the click that follows must not open the word detail. */
const CLICK_SUPPRESS_MS = 400;

const samePoint = (a: WordPoint | undefined, b: WordPoint) =>
  a?.verse === b.verse && a.index === b.index;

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

  // Link mode (roadmap 0024.5f, every logged-in user since 0024.6f, TSK side panel): refs of one verse are selected in the panel and
  // dropped (drag) or placed (tap / Enter) on a word of that verse. The notes selection is off meanwhile.
  const [linkModeOn, setLinkModeOn] = useState(false);
  /** Ctrl held (desktop): link mode meanwhile, so Ctrl-clicking pills selects several without the switch. */
  const [ctrlHeld, setCtrlHeld] = useState(false);
  const [linkSelection, setLinkSelection] = useState<{ verse: number; keys: string[] }>();
  /** The last placement was sent as a suggestion (202, non-maintainers): the hint bar confirms it. */
  const [linkProposed, setLinkProposed] = useState(false);
  // A selection (or the confirmation) keeps link mode on after Ctrl is released, until it is placed or cancelled.
  const linkMode =
    signedIn && showTsk && (linkModeOn || ctrlHeld || linkSelection !== undefined || linkProposed);
  const trackCtrl = signedIn && showTsk;
  useEffect(() => {
    if (!trackCtrl) {
      setCtrlHeld(false);
      return;
    }
    const down = (event: KeyboardEvent) => event.key === "Control" && setCtrlHeld(true);
    const up = (event: KeyboardEvent) => event.key === "Control" && setCtrlHeld(false);
    const release = () => setCtrlHeld(false);
    window.addEventListener("keydown", down);
    window.addEventListener("keyup", up);
    window.addEventListener("blur", release);
    return () => {
      window.removeEventListener("keydown", down);
      window.removeEventListener("keyup", up);
      window.removeEventListener("blur", release);
    };
  }, [trackCtrl]);
  const [linkDrag, setLinkDrag] = useState<{ verse: number; references: CrossReference[] }>();
  const [dropHover, setDropHover] = useState<WordPoint>();
  /** Last word a link was placed on: Shift on the next drop extends to a range from it. */
  const lastDrop = useRef<{ verse: number; position: number }>(undefined);
  const linkWord = useLinkTskWord();
  useEffect(() => {
    if (linkMode) {
      setSelection(undefined);
      return;
    }
    setLinkSelection(undefined);
    setLinkProposed(false);
    setLinkDrag(undefined);
    setDropHover(undefined);
  }, [linkMode]);
  const linkSelected = useMemo(() => new Set(linkSelection?.keys), [linkSelection]);
  const onLinkSelectedChange = useCallback((verse: number, keys: string[]) => {
    setLinkSelection(keys.length > 0 ? { verse, keys } : undefined);
    setLinkProposed(false);
  }, []);
  const onLinkDragStart = useCallback((verse: number, references: CrossReference[]) => {
    setLinkDrag({ verse, references });
  }, []);
  const onLinkDragEnd = useCallback(() => {
    setLinkDrag(undefined);
    setDropHover(undefined);
  }, []);
  const verseLink = useMemo<VerseLinkMode>(
    () => ({
      dragging: linkDrag !== undefined,
      onSelectedChange: onLinkSelectedChange,
      onDragStart: onLinkDragStart,
      onDragEnd: onLinkDragEnd,
    }),
    [linkDrag, onLinkSelectedChange, onLinkDragStart, onLinkDragEnd],
  );
  /** The verse whose words take the dragged or selected refs; words of other verses are no targets. */
  const linkVerse = linkMode ? (linkDrag?.verse ?? linkSelection?.verse) : undefined;
  function linkTo(verse: number, references: CrossReference[], position: number, extend: boolean) {
    if (!ref || references.length === 0) return;
    const last = lastDrop.current;
    const from = extend && last?.verse === verse ? last.position : position;
    if (!extend || last?.verse !== verse) lastDrop.current = { verse, position };
    linkWord.mutate(
      wordLinkRequest(
        { bookId: ref.bookId, chapter: ref.chapter, verse },
        references,
        from,
        position,
      ),
      {
        onSuccess: (result) => {
          setLinkSelection(undefined);
          setLinkProposed(isProposal(result));
        },
      },
    );
  }
  /** The selected refs of the selection verse, in list order. */
  function selectedRefs() {
    if (!linkSelection) return [];
    const keys = new Set(linkSelection.keys);
    return (referencesByVerse.get(linkSelection.verse) ?? []).filter((r) =>
      keys.has(crossReferenceKey(r)),
    );
  }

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
        if (point.verse === linkSelection.verse && word.basePosition !== undefined) {
          linkTo(point.verse, selectedRefs(), word.basePosition, event.shiftKey);
        }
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
    words.close();
    if (key !== undefined) focusWord(key);
  }
  const detailActions = useStableCallbacks({
    close: closeWord,
    step: stepWord,
    note: (verse: number) => startVerseNote(verse, false),
    editMapping: (word: ReaderWordRef) => openEditor(word.verse, wordElement(word.key)),
  });
  const { selectOriginal, nextTool } = useStableCallbacks({
    nextTool: nextMode,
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
    dragOver: (event: ReactDragEvent, point: WordPoint) => {
      if (!linkDrag) return;
      event.preventDefault();
      try {
        event.dataTransfer.dropEffect = "link";
      } catch {
        // no data transfer (tests)
      }
      if (!samePoint(dropHover, point)) setDropHover(point);
    },
    dragLeave: (point: WordPoint) =>
      setDropHover((current) => (samePoint(current, point) ? undefined : current)),
    drop: (event: ReactDragEvent, point: WordPoint, word: WordToken) => {
      event.preventDefault();
      const references = linkDrag?.references ?? [];
      setLinkDrag(undefined);
      setDropHover(undefined);
      if (word.basePosition !== undefined) {
        linkTo(point.verse, references, word.basePosition, event.shiftKey);
      }
    },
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
      if (event.target instanceof Element && event.target.closest("[data-mapping-editor]")) return;
      // a modal (notes overlay, search, dialogs) owns the keyboard
      if (document.querySelector("dialog[open]")) return;
      if (event.key === "Escape" && words.selected()) {
        event.preventDefault();
        detailActions.close();
        return;
      }
      if (event.key === "Escape" && linkSelection) {
        setLinkSelection(undefined);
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
    detailActions,
    nextTool,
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
    words.hoverOriginals([]);
    setEditingVerse(undefined);
    setReviseVerse(undefined);
    setNotesRequest(undefined);
    lastVerseDraft.current = undefined;
    setSelection(undefined);
    setReanchor(undefined);
    lastClicked.current = undefined;
    setLinkSelection(undefined);
    lastDrop.current = undefined;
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
        <BibleChapterPicker books={books} />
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

  const rail = sideMode !== "off" && (
    <SidePanelRail
      mode={sideMode}
      variant={hasLeftColumn ? "column" : "inline"}
      status={side.status}
      edition={side.edition}
      onRetry={side.retry}
      lxxForm={
        ref.bookId === DANIEL_BOOK_ID
          ? { value: side.lxxForm, onChange: side.setLxxForm }
          : undefined
      }
      tsk={{
        onlyHighlighted: side.onlyHighlighted,
        onOnlyHighlightedChange: side.setOnlyHighlighted,
        edit: signedIn ? { checked: side.tskEditMode, onChange: side.setTskEditMode } : undefined,
        curate: canRevise ? { checked: side.curateTsk, onChange: side.setCurateTsk } : undefined,
        link: signedIn
          ? {
              // shows the effective state: on while Ctrl is held or a selection is pending
              checked: linkMode,
              onChange: (on: boolean) => {
                setLinkModeOn(on);
                if (!on) {
                  setLinkSelection(undefined);
                  setLinkProposed(false);
                }
              },
            }
          : undefined,
      }}
    />
  );

  return (
    <>
      <title>{title}</title>
      <HeaderPickerBar>
        <div className="min-w-0 flex-1 laptop:w-40 laptop:flex-none">
          <BibleChapterPicker books={books} currentBookId={book.id} currentChapter={ref.chapter} />
        </div>
        <div className="flex h-10 shrink-0 items-center">
          <LevelSlider
            levels={reader.levels}
            value={reader.level}
            onChange={(level) => {
              reader.setLevel(level);
              trackRevisionLevel(level);
            }}
            label={t("bible.revision.levelSlider")}
          />
        </div>
        {hasLeftColumn && (
          <Button
            variant="ghost"
            size="sm"
            aria-pressed={sideMode !== "off"}
            aria-label={t("bible.sidePanel.toggleLeft")}
            title={t("bible.sidePanel.toggleLeft")}
            onClick={side.toggleLeftColumn}
          >
            <Icon name="columnLeft" size="md" />
          </Button>
        )}
      </HeaderPickerBar>
      <ReaderColumns
        ref={colRef}
        columns={side.columns}
        head={
          <>
            {" "}
            <header className="flex items-center justify-between gap-4">
              <ChapterNavLink
                target={prev}
                direction="previous"
                label={prev ? reference(prev) : undefined}
              />
              <div className="flex items-start gap-1">
                <h1 className="text-center font-scripture text-3xl font-semibold md:text-4xl">
                  {reference(ref)}
                </h1>
                {markerFor("chapter", (count) =>
                  t("notes.markerChapter", { count, reference: reference(ref) }),
                )}
              </div>
              <ChapterNavLink
                target={next}
                direction="next"
                label={next ? reference(next) : undefined}
              />
            </header>
            <div className="mt-2 flex flex-wrap items-center justify-center gap-2">
              <SidePanelModeToolbar
                mode={sideMode}
                onModeChange={changeSideMode}
                lxxAvailable={lxxAvailable}
                syntaxAvailable={syntaxAvailable}
              />
              <Button
                variant="ghost"
                size="sm"
                aria-label={t("notes.addChapter")}
                title={t("notes.addChapter")}
                onClick={() => startNote({ kind: "chapter" })}
              >
                <svg
                  aria-hidden="true"
                  viewBox="0 0 24 24"
                  className="size-5"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth="2"
                  strokeLinecap="round"
                  strokeLinejoin="round"
                >
                  {NOTE_ADD_ICON_PATHS.map((d) => (
                    <path key={d} d={d} />
                  ))}
                </svg>
              </Button>
              {signedIn && (
                <Button
                  variant="secondary"
                  size="sm"
                  aria-pressed={tracking}
                  aria-label={t("reading.tracking")}
                  title={t("reading.tracking")}
                  onClick={() => setTracking(!tracking)}
                >
                  <svg
                    aria-hidden="true"
                    viewBox="0 0 24 24"
                    className="size-5"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth="2"
                    strokeLinecap="round"
                    strokeLinejoin="round"
                  >
                    <path d="M6 3h12v18l-6-4-6 4Z" />
                    <path d="m9 9.5 2.2 2.2L15 8" />
                  </svg>
                </Button>
              )}
              {canRevise && (
                <Button variant="ghost" size="sm" onClick={() => setAiRange({ fromVerse: 1 })}>
                  {t("agent.chapter.aiRedo")}
                </Button>
              )}
            </div>
            {markQuery !== "" && (
              <div className="mt-2 flex justify-center">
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
            {linkMode &&
              (linkSelection || linkWord.isPending || linkWord.isError || linkProposed) && (
                <TskLinkHint
                  selection={
                    linkSelection && {
                      verse: linkSelection.verse,
                      count: linkSelection.keys.length,
                    }
                  }
                  proposed={linkProposed}
                  pending={linkWord.isPending}
                  error={linkWord.isError ? linkWord.error : null}
                  onCancel={() => {
                    setLinkSelection(undefined);
                    setLinkProposed(false);
                    linkWord.reset();
                  }}
                />
              )}
          </>
        }
        left={
          hasLeftColumn && sideMode !== "off"
            ? { tools: side.leftTools, active: sideMode, onChange: changeSideMode, children: rail }
            : undefined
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
        {!hasLeftColumn && rail}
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
          className={`reader-text mt-6 font-scripture text-lg leading-relaxed md:text-xl laptop:text-2xl ${dragging ? "select-none" : ""}`}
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
                <div
                  key={v.verse}
                  id={`v${v.verse}`}
                  data-verse={v.verse}
                  className={`verse-row relative mt-2 ${passageVerses.has(v.verse) ? "bg-mark-passage" : ""} ${v.revised ? "before:absolute before:inset-y-0 before:-left-3 before:w-1 before:bg-accent" : ""}`}
                  {...(v.revised && {
                    role: "group",
                    title: revisedLabel(v.revised.level),
                    "aria-label": revisedLabel(v.revised.level),
                  })}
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
                    <p className={reading ? "relative ps-11" : undefined}>
                      {reading ? (
                        <ReadingVerseNumber store={reading.store} verse={v.verse} />
                      ) : (
                        <sup className="mr-1 text-xs text-fg-muted">{v.verse}</sup>
                      )}
                      {markerFor(v.verse, (count) =>
                        t("notes.markerVerse", { count, verse: v.verse }),
                      )}
                      {v.words.map((word, index) => {
                        const key = wordKey(word);
                        const point = { verse: v.verse, index };
                        const dropTarget = linkVerse === v.verse && word.basePosition !== undefined;
                        const pageMark: PageMark | undefined =
                          dropTarget && samePoint(dropHover, point)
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
                        {mappingData && verseView === "original" && !showTsk && (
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
                  {side.versesReady && sideMode !== "off" && (
                    <VerseSide
                      mode={sideMode}
                      verse={v.verse}
                      bookId={ref.bookId}
                      chapter={ref.chapter}
                      level={reader.level}
                      reference={`${reference(ref)},${v.verse}`}
                      books={books}
                      references={referencesByVerse.get(v.verse)}
                      onlyHighlighted={side.onlyHighlighted}
                      showHidden={side.tskCurate}
                      editable={signedIn && side.tskEditMode}
                      suggest={signedIn && !canRevise}
                      link={linkMode ? verseLink : undefined}
                      linkSelected={linkSelection?.verse === v.verse ? linkSelected : undefined}
                      flashKeys={side.wordFlash?.verse === v.verse ? side.wordFlash.keys : NO_KEYS}
                      onHoverReference={side.onHoverReference}
                      original={side.originalsByVerse.get(v.verse)}
                      language={side.originals.data?.language ?? "greek"}
                      lexicon={side.originals.data?.lexicon}
                      words={words}
                      onSelectOriginal={hasLeftColumn ? selectOriginal : undefined}
                      searchIds={searchMarks.original.get(v.verse) ?? NO_IDS}
                      edition={side.greekEdition}
                      similar={side.similarByVerse.get(v.verse)}
                      onHoverSimilar={side.onHoverSimilar}
                      syntax={side.syntaxByVerse.get(v.verse)}
                      syntaxStore={side.syntaxStore}
                      onSyntaxNavigate={side.onSyntaxNavigate}
                      lxx={side.lxxByVerse.get(v.verse)}
                      lxxForm={side.lxxForm}
                      onHoverLxxWord={side.onHoverLxxWord}
                    />
                  )}
                </div>
              );
            })}
          {side.showSyntax && side.syntax.data && side.originals.data && (
            <div className="verse-row mt-2">
              <div className="verse-main" />
              <SyntaxFooter language={side.syntax.data.language} />{" "}
            </div>
          )}
        </article>
        <footer className="mt-8 flex justify-between">
          <ChapterNavLink
            target={prev}
            direction="previous"
            label={prev ? reference(prev) : undefined}
            withLabel
          />
          <ChapterNavLink
            target={next}
            direction="next"
            label={next ? reference(next) : undefined}
            withLabel
          />
        </footer>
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
    </>
  );
}
