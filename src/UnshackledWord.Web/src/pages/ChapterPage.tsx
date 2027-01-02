import { useQueryClient } from "@tanstack/react-query";
import {
  Fragment,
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
import { MappingEditor, type MappingSaveError } from "@/components/MappingEditor";
import { NoteMarker } from "@/components/NoteMarker";
import { NotesOverlay } from "@/components/NotesOverlay";
import { OriginalVerse } from "@/components/OriginalVerse";
import { ReaderColumns } from "@/components/ReaderColumns";
import { ReaderViewMenu } from "@/components/ReaderViewMenu";
import { ReaderWide } from "@/components/ReaderWide";
import { ReadingVerseNumber } from "@/components/ReadingVerseNumber";
import { RevisionEditor } from "@/components/RevisionEditor";
import { SearchMarkBar } from "@/components/SearchMarkBar";
import { SpeakerLegend } from "@/components/SpeakerLegend";
import { VersionMenu } from "@/components/VersionMenu";
import { trackRevisionLevel } from "@/lib/analytics";
import { ApiError, describeApiErrors } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole, isAdmin } from "@/lib/auth/roles";
import { adjacentChapter, bookName, chapterPath, parseChapterParams } from "@/lib/bible/books";
import { LightSurfacesContext, useLightTheme } from "@/lib/bible/lightSurfaces";
import {
  chapterWordsQuery,
  useBibleStructure,
  useChapterWords,
  useNoBibleText,
} from "@/lib/bible/queries";
import {
  isPaneTool,
  isPassageTool,
  type PassageTool,
  standsInPane,
} from "@/lib/bible/readerLayout";
import { useReaderView } from "@/lib/bible/readerView";
import { revealWord, wordElement } from "@/lib/bible/revealWord";
import { useSpeakerSetting } from "@/lib/bible/speakerSetting";
import { SpeakerStore, speakerLegendEntries, useChapterSpeakers } from "@/lib/bible/speakers";
import type { BibleStructureBook, ChapterRef, VerseWords, WordToken } from "@/lib/bible/types";
import { useReaderLayout } from "@/lib/bible/useReaderLayout";
import { useSaveVerseMapping, useVerseMapping } from "@/lib/bible/verseMapping";
import { VERSE_NUMBER_GUTTER } from "@/lib/bible/verseNumberStyle";
import { parseVerseSelection } from "@/lib/bible/verseSelection";
import { hasWordDetail } from "@/lib/bible/wordSelection";
import { wordKey } from "@/lib/bible/words";
import { useActiveColorLayer } from "@/lib/colorLayers/choice";
import { OriginalTagsContext } from "@/lib/colorLayers/originalTags";
import { ColorTagStore } from "@/lib/colorLayers/store";
import type { Note, NoteTarget } from "@/lib/notes/api";
import { useChapterNotes } from "@/lib/notes/queries";
import {
  isWordSelected,
  selectionRange,
  selectionTarget,
  type WordPoint,
} from "@/lib/notes/selection";
import { useShowOthersNotes } from "@/lib/notes/showOthers";
import { useReadingTracking } from "@/lib/reading/settings";
import { useChapterReading } from "@/lib/reading/useChapterReading";
import { useRangePaint } from "@/lib/reading/useRangePaint";
import { reviewMarkers, toMappingData } from "@/lib/revision/mapping";
import { useRevisionMapping, useSaveRevisionMapping } from "@/lib/revision/queries";
import { useReaderLevel } from "@/lib/revision/readerLevel";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { BookReaderPage } from "./BookReaderPage";
import { ChapterColorTags } from "./chapter/ChapterColorTags";
import { ChapterMenu } from "./chapter/ChapterMenu";
import { ChapterReadingStatus } from "./chapter/ChapterReadingStatus";
import { ColorTagAction } from "./chapter/ColorTagAction";
import { ColumnToggles } from "./chapter/ColumnToggles";
import { EyeCrossReferences } from "./chapter/EyeCrossReferences";
import { clearEditorRequest, pendingEditor } from "./chapter/editorHandoff";
import { MaculaFooter } from "./chapter/MaculaFooter";
import { NoteSelectionAction } from "./chapter/NoteSelectionAction";
import { groupNotes } from "./chapter/noteMarkers";
import { hasPosition, isSearchHit, NO_SEARCH_MARKS } from "./chapter/pageMarks";
import { ReaderDock } from "./chapter/ReaderDock";
import { type PageMark, ReaderWord } from "./chapter/ReaderWord";
import { ReanchorNotice } from "./chapter/ReanchorNotice";
import { StudyToolContext } from "./chapter/StudyToolContext";
import { OwnSpeakerPending } from "./chapter/speakers/OwnSpeakerProposals";
import { SpeakerEditor } from "./chapter/speakers/SpeakerEditor";
import { TskLinkHint } from "./chapter/TskLinkHint";
import { useActiveVerse } from "./chapter/useActiveVerse";
import { useChapterOpenEvent } from "./chapter/useChapterOpenEvent";
import { useChapterSidePanel } from "./chapter/useChapterSidePanel";
import { useNoteSelection } from "./chapter/useNoteSelection";
import { useNoteLink, useReaderNotes } from "./chapter/useReaderNotes";
import { useSearchMarks } from "./chapter/useSearchMarks";
import { useStudyViews } from "./chapter/useStudyViews";
import { useTskLinkMode } from "./chapter/useTskLinkMode";
import { useReaderStores, useWordControls } from "./chapter/useWordControls";
import { VerseActions } from "./chapter/VerseActions";
import { VerseColorTags } from "./chapter/VerseColorTags";
import { VerseRefsCompact } from "./chapter/VerseRefsCompact";
import { VerseRefsRow } from "./chapter/VerseRefsRow";
import { VerseRow } from "./chapter/VerseRow";
import { VerseNumber } from "./chapter/VerseSelect";
import { VerseSide } from "./chapter/VerseSide";
import { WordDetailPanel } from "./chapter/WordDetailPanel";
import { WordHoverTip } from "./chapter/WordHoverTip";

const NO_IDS: ReadonlySet<number> = new Set();

const NO_VERSES: VerseWords[] = [];

function isTypingTarget(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  return (
    target instanceof HTMLInputElement ||
    target instanceof HTMLTextAreaElement ||
    target instanceof HTMLSelectElement ||
    target.isContentEditable
  );
}

/** The reader of one chapter: as running text, or as the book view (`uw.reader.view`). */
export function ChapterPage() {
  const params = useParams();
  const view = useReaderView();
  // a chosen colour layer (roadmap 0044) makes the text and the panels that show tags light
  const layerId = useActiveColorLayer();
  const structure = useBibleStructure();
  const books = structure.data;
  const ref = parseChapterParams(params.bookId, params.chapter, books);
  const { t } = useTranslation();
  useChapterOpenEvent(books, ref);
  if (view === "book" && books && ref) {
    return (
      <LightSurfacesContext value={layerId !== undefined}>
        <BookReaderPage books={books} chapterRef={ref} />
      </LightSurfacesContext>
    );
  }
  // the running text must not start on the way to the book: it would fetch and follow the link itself
  if (view === "book" && structure.isPending) {
    return <p className="text-fg-muted">{t("bible.chapter.loading")}</p>;
  }
  return (
    <LightSurfacesContext value={layerId !== undefined}>
      <FlowChapterPage />
    </LightSurfacesContext>
  );
}

function FlowChapterPage() {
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
  const { words, sheet, sheetTools } = useReaderStores();
  // Word selection for notes (roadmap 0023.2f)
  const noteSelection = useNoteSelection(words);
  const { selection, setSelection, dragging } = noteSelection;
  useLayoutEffect(() => words.setVerses(verses.data ?? NO_VERSES), [words, verses.data]);
  // Speaker colours (roadmap 0041.4f): asked for only while they are on
  const speakerSetting = useSpeakerSetting();
  const speakers = useChapterSpeakers(
    books && reader.ready ? ref : null,
    reader.level,
    speakerSetting !== "off",
  );
  const [speakerStore] = useState(() => new SpeakerStore());
  // Colour layer (roadmap 0044.5f): loaded by `ChapterColorTags`, drawn by a surface per verse
  const layerId = useActiveColorLayer();
  const [tagStore] = useState(() => new ColorTagStore());
  const legendEntries = useMemo(
    () => speakerLegendEntries(speakers.data, speakerSetting === "jesus", i18n.language),
    [speakers.data, speakerSetting, i18n.language],
  );
  const { refetch: refetchSpeakers } = speakers;
  const retrySpeakers = useCallback(() => void refetchSpeakers(), [refetchSpeakers]);
  /** Verse whose study data the side column shows; outside React too, so only the rows that change re-render. */
  const activeVerse = useActiveVerse(ref, verseNumbers, words);
  const {
    detailActions,
    detailTakesFocus,
    toggleWord,
    hoverWord,
    selectOriginal,
    goToVerse,
    escapeKey,
    wordKeys,
  } = useWordControls({
    words,
    sheet,
    activeVerse,
    showVerse: (verse) => {
      const element = document.getElementById(`v${verse}`);
      if (element) revealWord(element);
    },
    isTouch: noteSelection.isTouch,
    onSelectOriginal: () => setSelection(undefined),
    note: (verse) => startVerseNote(verse, false),
    editMapping: (word) => openEditor(word.verse, wordElement(word.key)),
  });
  const layout = useReaderLayout();
  const [editingVerse, setEditingVerse] = useState<number>();
  const [verseView, setVerseView] = useState<"original" | "align">("original");
  /** Verse whose revision panel is open; independent of the original-text / mapping view (eye icon). */
  const [reviseVerse, setReviseVerse] = useState<number>();
  /** Range the "KI neu zuordnen" dialog was opened with (a verse from the mapping editor, the chapter from its header). */
  const [aiRange, setAiRange] = useState<{ fromVerse: number; toVerse?: number }>();
  /** Verse whose speaker editor is open (roadmap 0041.6f). */
  const [speakerVerse, setSpeakerVerse] = useState<number>();
  const speakerTriggerRef = useRef<HTMLElement | null>(null);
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

  const search = useSearchMarks(books, ref, reader.level);
  const searchMarks = search.byChapter.get(ref?.chapter ?? 0) ?? NO_SEARCH_MARKS;

  // Study data (TSK / Grundtext / Satzbau / LXX / similar verses): in the left column, or under each verse without one.
  const side = useChapterSidePanel({
    ref,
    layout,
    level: reader.level,
    canRevise,
    colRef,
    eyeOriginalOpen,
    speakerColors: speakerSetting !== "off",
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
  /** Then the tools stand between the verses: a mark that goes on is open there. */
  const noSideColumns = !hasLeftColumn && layout.right.length === 0;
  const textTheme = useLightTheme();
  const originalVerses = side.originalsByVerse;
  useLayoutEffect(
    () =>
      speakerStore.set([{ verses: verses.data, originals: originalVerses, data: speakers.data }]),
    [speakerStore, verses.data, originalVerses, speakers.data],
  );
  const chapterOf = useStableCallbacks({ of: () => ref }).of;
  // Notes (roadmap 0023): markers at verse numbers, words and the heading open the notes overlay (`NotesOverlay`,
  // also `N`). MDXEditor is only fetched once a note is shown or written (lazy chunks inside the overlay).
  const { showOthers, setShowOthers } = useShowOthersNotes();
  const notes = useChapterNotes(books ? ref : null, reader.level, showOthers);
  const noteMarkers = useMemo(
    () => groupNotes(notes.data ?? [], verses.data ?? NO_VERSES),
    [notes.data, verses.data],
  );
  const noteActions = useReaderNotes({
    chapter: ref,
    notes: notes.data,
    clearSelection: () => setSelection(undefined),
  });
  const {
    request: notesRequest,
    setRequest: setNotesRequest,
    reanchor,
    setReanchor,
    openNote,
    startVerseNote,
  } = noteActions;
  // The "⋯" menu beside the heading gets stable props, so a word hover never re-renders it.
  const onChapterNote = useCallback(
    () => setNotesRequest({ passage: { kind: "chapter" }, write: true, filter: "chapter" }),
    [setNotesRequest],
  );
  const onChapterAi = useCallback(() => setAiRange({ fromVerse: 1 }), []);
  const chapterTracking = useMemo(
    () => (signedIn ? { value: tracking, onChange: setTracking } : undefined),
    [signedIn, tracking, setTracking],
  );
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

  // Link mode of the TSK panel: the notes selection is off meanwhile, the words of the verse are drop targets. The TSK
  // shows its switch in a side column, and on the tab Verweise of the study sheet.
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
  const tskLinkable = showTsk || sheetShowsTsk;
  const link = useTskLinkMode(signedIn && tskLinkable, ref, referencesByVerse);
  const { on: linkMode, selection: linkSelection, verseLink, reset: resetLink } = link;
  useEffect(() => {
    if (linkMode) setSelection(undefined);
  }, [linkMode, setSelection]);
  function wordPointerDown(event: ReactPointerEvent, point: WordPoint) {
    // the press opens the detail or starts a drag: the hover card is in the way
    words.hover(undefined);
    // link mode: no note selection (drag, long press), the words are drop targets
    if (linkMode) return;
    noteSelection.pointerDown(event, point);
  }
  function wordPointerEnter(event: ReactPointerEvent, point: WordPoint) {
    if (!linkMode) noteSelection.pointerEnter(event, point);
  }
  function wordClick(event: ReactMouseEvent<HTMLElement>, point: WordPoint, word: WordToken) {
    if (noteSelection.isSuppressed(point)) return;
    if (linkMode) {
      // tap / Enter with a selection places it on a word of its verse; without one the word detail opens
      if (linkSelection) {
        link.place(point, word, event.shiftKey);
        return;
      }
      toggleWord(wordKey(word), event);
      return;
    }
    if (noteSelection.clickSelect(event, point, reanchor !== undefined)) return;
    toggleWord(wordKey(word), event);
  }

  const selected = useMemo(() => {
    if (!selection || !verses.data) return undefined;
    const target = selectionTarget(selection, verses.data);
    return target && { target, end: selectionRange(selection).end };
  }, [selection, verses.data]);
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

  /** Speech bubble: opens or closes the speaker editor below the verse; the mapping editor makes room for it. */
  function toggleSpeakers(verse: number, trigger: HTMLElement) {
    if (speakerVerse === verse) {
      closeSpeakers();
      return;
    }
    speakerTriggerRef.current = trigger;
    words.close();
    setEditingVerse(undefined);
    saveMapping.reset();
    setSpeakerVerse(verse);
  }

  function closeSpeakers() {
    setSpeakerVerse(undefined);
    speakerTriggerRef.current?.focus();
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

  const { selectVerse, openRefs, nextTool, clearLinkSelection } = useStableCallbacks({
    clearLinkSelection: link.clearSelection,
    nextTool: nextMode,
    /** A tap on the compact references under a verse: that verse becomes the active one, below 80rem the sheet opens on the tool. */
    openRefs: (tool: PassageTool, verse: number) => {
      words.close();
      activeVerse.select(verse);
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
  });
  const wordEvents = useStableCallbacks({
    click: wordClick,
    pointerDown: wordPointerDown,
    pointerMove: noteSelection.pointerMove,
    pointerEnter: wordPointerEnter,
    hover: hoverWord,
    unhover: () => words.hover(undefined),
    contextMenu: noteSelection.contextMenu,
    dragOver: link.dragOver,
    dragLeave: link.dragLeave,
    drop: link.drop,
  });

  const chapterName = (r: ChapterRef) => {
    const target = books?.find((b) => b.id === r.bookId);
    return target ? `${bookName(target, i18n.language)} ${r.chapter}` : "";
  };
  const { tskTools, toolHead, pane, renderSheetTool } = useStudyViews({
    side,
    chapter: ref,
    chapterLabel: ref ? chapterName(ref) : "",
    level: reader.level,
    books,
    words,
    activeVerse,
    signedIn,
    canRevise,
    selectOriginal,
    onVerse: goToVerse,
    onNote: detailActions.note,
    link: { on: linkMode, setOn: link.setOn, selection: linkSelection, verseLink },
    searchIds: searchMarks.original,
    hasColumn: hasLeftColumn,
    inlineSwitch: true,
    speakers: { store: speakerStore, setting: speakerSetting },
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
        event.target.closest('[data-mapping-editor], [data-speaker-editor], [role="menu"]')
      ) {
        return;
      }
      // a modal (notes overlay, search, dialogs) owns the keyboard
      if (document.querySelector("dialog[open]")) return;
      if (escapeKey(event)) return;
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
      if (wordKeys(event)) return;
      if (event.key === "ArrowLeft" && prevPath) navigate(prevPath);
      if (event.key === "ArrowRight" && nextPath) navigate(nextPath);
    }
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [
    prevPath,
    nextPath,
    navigate,
    escapeKey,
    wordKeys,
    nextTool,
    clearLinkSelection,
    selection,
    selected,
    reanchor,
    linkSelection,
    setSelection,
    setReanchor,
    setNotesRequest,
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
    setSpeakerVerse(undefined);
    noteActions.reset();
    noteSelection.reset();
    resetLink();
  }, [bookId, chapterNumber]);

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

  // the hash scrolls to the verse of the note
  useNoteLink(ref, notes.data, openNote);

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

  // `?speakers=<verse>` (review page "Offen") opens the speaker editor of that verse once per chapter visit
  const speakersParam = new URLSearchParams(location.search).get("speakers");
  const openedSpeakersKey = useRef<string | undefined>(undefined);
  useEffect(() => {
    if (!signedIn || !verses.isSuccess || !speakersParam) return;
    const verse = Number(speakersParam);
    const key = `${bookId}:${chapterNumber}:${verse}`;
    if (openedSpeakersKey.current === key || !verses.data.some((v) => v.verse === verse)) return;
    openedSpeakersKey.current = key;
    words.close();
    setSpeakerVerse(verse);
  }, [signedIn, verses.isSuccess, verses.data, bookId, chapterNumber, speakersParam, words]);

  // an editor asked for in the book view opens here, at the same verse
  // biome-ignore lint/correctness/useExhaustiveDependencies: openEditor only resets local state
  useEffect(() => {
    const request =
      verses.isSuccess && bookId !== undefined && chapterNumber !== undefined
        ? pendingEditor(bookId, chapterNumber)
        : undefined;
    if (!request) return;
    // after the effects of the mount, which close every editor
    const timer = setTimeout(() => {
      clearEditorRequest();
      if (request.kind === "map") openEditor(request.verse, null);
      else if (request.kind === "revise") setReviseVerse(request.verse);
      else setAiRange({ fromVerse: 1 });
    });
    return () => clearTimeout(timer);
  }, [verses.isSuccess, bookId, chapterNumber]);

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
  const reference = chapterName;
  const title = `${reference(ref)} – ${t("app.name")}`;
  /** The word belongs to what is hovered in the eye panel or to a hovered reference with word links. */
  const isLinked = (verse: number, word: WordToken) =>
    (pillWords?.verse === verse && hasPosition(pillWords, word)) ||
    (hasWordDetail(word) && linked.german.has(word.revisionWordId ?? word.id));
  const revisedLabel = (level: number) =>
    t("bible.revision.revisedMark", {
      level: reader.levels.find((l) => l.level === level)?.name ?? level,
    });

  const { rowTools, rightMode } = side;
  const heads = side.inlineTools.filter((tool) => side.statusOf(tool) === "error");
  const showLinkHint = linkMode && (linkSelection || link.pending || link.error || link.proposed);

  return (
    <OriginalTagsContext value={tagStore.originals}>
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
          <ReaderViewMenu />
        </HeaderSlot>
        <ColumnToggles
          layout={layout}
          leftShown={sideMode !== "off"}
          rightShown={rightMode !== undefined}
          onToggle={side.toggleColumn}
        />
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
              />
            </header>
          }
          strip={
            search.bar || showLinkHint ? (
              <>
                {search.bar && (
                  <div className="flex justify-center py-1">
                    <SearchMarkBar {...search.bar} />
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
                  pane: standsInPane(sideMode) && pane(sideMode),
                }
              : undefined
          }
          right={
            rightMode && {
              tools: layout.right,
              active: rightMode,
              onChange: (tool) => isPaneTool(tool) && side.setRightTool(tool),
              children: toolHead(rightMode),
              pane: standsInPane(rightMode) && pane(rightMode),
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
              level={reader.level}
              chapterOf={chapterOf}
              lxxAvailable={lxxAvailable}
              syntaxAvailable={syntaxAvailable}
            />
          }
        >
          {speakerSetting !== "off" && (
            <SpeakerLegend
              entries={legendEntries}
              status={speakers.data ? "ready" : speakers.isError ? "error" : "loading"}
              mode={speakerSetting}
              onRetry={retrySpeakers}
            />
          )}
          {layerId !== undefined && (
            <ChapterColorTags
              layerId={layerId}
              chapter={ref}
              level={reader.level}
              verses={verses.data}
              store={tagStore}
              fewLxxLinks={side.fewLxxLinks}
            />
          )}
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
          {/* a failed tool under the verses, with its status (the sheet has the options) */}
          {!hasLeftColumn && heads.length > 0 && (
            <div className="flex flex-wrap items-start gap-x-6 gap-y-3">
              {heads.map((tool) => (
                <Fragment key={tool}>{toolHead(tool)}</Fragment>
              ))}
            </div>
          )}
          <ReanchorNotice notes={noteActions} chapterLabel={reference(ref)} />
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
            data-speakers={speakerSetting === "off" ? undefined : speakerSetting}
            className={`reader-text mt-2 font-scripture md:mt-6 text-lg leading-relaxed md:text-xl laptop:text-2xl ${dragging ? "select-none" : ""}`}
          >
            {textTheme && !!verses.data?.length && (
              <div aria-hidden="true" data-theme={textTheme} className="reader-sheet" />
            )}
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
                    theme={hasLeftColumn ? undefined : textTheme}
                    revisedLabel={v.revised && revisedLabel(v.revised.level)}
                  >
                    {bracket && (
                      <span
                        aria-hidden="true"
                        data-theme={textTheme}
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
                    <div
                      className="verse-main"
                      data-theme={textTheme}
                      data-tagged={layerId === undefined ? undefined : ""}
                    >
                      {layerId !== undefined && (
                        <VerseColorTags
                          store={tagStore}
                          verse={v.verse}
                          throughGaps={
                            !editing &&
                            !revising &&
                            speakerVerse !== v.verse &&
                            !(noSideColumns && rowTools.length > 0)
                          }
                        />
                      )}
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
                                  : isSearchHit(searchMarks, v.verse, word)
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
                                speakers={speakerStore}
                                tags={tagStore}
                                events={wordEvents}
                                word={word}
                                verse={v.verse}
                                index={index}
                                pageMark={pageMark}
                                carriesLink={hasPosition(tskLinkedWords.get(v.verse), word)}
                                dropTarget={dropTarget}
                                detailId={detailId}
                              />
                              {renderMarker(
                                noteMarkers.byWord.get(key),
                                undefined,
                                (count, first) =>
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
                                  onAct={noteActions.actOnSelection}
                                  onCancel={() => setSelection(undefined)}
                                  extra={
                                    signedIn &&
                                    reanchor === undefined &&
                                    selection && (
                                      <ColorTagAction
                                        selection={selection}
                                        verses={verses.data ?? NO_VERSES}
                                        chapter={ref}
                                        level={reader.level}
                                        onDone={() => setSelection(undefined)}
                                      />
                                    )
                                  }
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
                          onSpeakers={signedIn ? toggleSpeakers : undefined}
                          speaking={speakerVerse === v.verse}
                          reading={reading?.store}
                        />
                        {signedIn && !canRevise && (
                          <OwnSpeakerPending chapter={ref} verse={v.verse} />
                        )}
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
                              <Button
                                variant="secondary"
                                size="sm"
                                onClick={() => mapping.refetch()}
                              >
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
                              tagAt={{ bookId: ref.bookId, chapter: ref.chapter, verse: v.verse }}
                              linkedIds={linked.original}
                              searchIds={searchMarks.original.get(v.verse)}
                              onHoverWord={setHoveredOriginalId}
                              speakers={speakerStore}
                              showLemma={showLemma}
                              onToggleLemma={() => setShowLemma(!showLemma)}
                              showStrongs={showStrongs}
                              showMorphology={showMorphology}
                              onToggleStrongs={() => setShowStrongs(!showStrongs)}
                              onToggleMorphology={() => setShowMorphology(!showMorphology)}
                            />
                          )}
                          {mappingData &&
                            verseView === "original" &&
                            !side.tskInline &&
                            !showTsk && (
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
                      {signedIn && speakerVerse === v.verse && (
                        <div id={`speakers-v${v.verse}`}>
                          <ReaderWide>
                            <SpeakerEditor
                              chapter={ref}
                              verse={v.verse}
                              level={reader.level}
                              role={canRevise ? "maintainer" : "user"}
                              onClose={closeSpeakers}
                            />
                          </ReaderWide>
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
                          linkKeys={
                            linkSelection?.verse === v.verse ? linkSelection.keys : undefined
                          }
                        />
                      ) : isPassageTool(tool) ? (
                        <VerseRefsCompact
                          key={tool}
                          tool={tool}
                          verse={v.verse}
                          books={books}
                          references={tool === "tsk" ? referencesByVerse.get(v.verse) : undefined}
                          tsk={tskTools}
                          similar={
                            tool === "similar" ? side.similarByVerse.get(v.verse) : undefined
                          }
                          onOpen={openRefs}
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
                          speakers={speakerStore}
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
                <MaculaFooter tool="syntax" language={side.syntax.data.language} />
              </div>
            )}
            {side.rowTools.includes("lxx") && side.lxxHasMacula && (
              <div className="verse-row mt-2">
                <div className="verse-main" />
                <MaculaFooter tool="lxx" language="hebrew" />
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
          onReanchor={signedIn ? noteActions.startReanchor : undefined}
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
    </OriginalTagsContext>
  );
}
