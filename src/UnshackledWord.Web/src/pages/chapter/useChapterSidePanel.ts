import {
  type RefObject,
  useCallback,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { useLocation, useNavigate } from "react-router";
import type { ActiveVerseStore } from "@/lib/bible/activeVerse";
import { chapterPath } from "@/lib/bible/books";
import { mainEditionCodes, useGreekEditionFilter } from "@/lib/bible/greekEditions";
import { hasLxx, lxxHebrewWordIds, lxxWordsOfHebrew, useLxxForm } from "@/lib/bible/lxx";
import { useGreekEditions } from "@/lib/bible/queries";
import {
  INLINE_TOOL_ORDER,
  type ReaderLayout,
  type ReaderSide,
  readerColumns,
  type StudyTool,
  standsInPane,
  type VerseTool,
} from "@/lib/bible/readerLayout";
import { effectiveTool, nextTool, useReaderSettings } from "@/lib/bible/readerSettings";
import {
  hasSyntaxBook,
  nextSidePanelMode,
  type SidePanelMode,
  sidePanelModes,
  useChapterCrossReferences,
  useChapterOriginals,
  useChapterSimilarVerses,
  useChapterSyntax,
  useLxxChapter,
  useTskOnlyHighlighted,
} from "@/lib/bible/sidePanel";
import {
  buildSyntaxIndex,
  createSyntaxHoverStore,
  type SyntaxHoverStore,
  useSyntaxGermanHighlight,
} from "@/lib/bible/syntaxHover";
import type {
  ChapterRef,
  CrossReference,
  CrossReferenceWordLink,
  GetChapterCrossReferencesResponse,
  GetSimilarVersesResponse,
  SimilarVerseHit,
  SyntaxTarget,
} from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import type { StudyToolOptionsProps } from "./StudyToolOptions";

const NO_SHEET_TOOLS: readonly StudyTool[] = [];

/** Scrolls a verse of the open chapter into view (smooth unless the reader prefers reduced motion). */
function scrollToVerse(verse: number) {
  const reduce = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;
  document
    .getElementById(`v${verse}`)
    ?.scrollIntoView?.({ behavior: reduce ? "auto" : "smooth", block: "center" });
}

/** Positions of the marked words of a verse: in the shown wording (revised verse) and of Elb1871. */
export interface WordPositions {
  shown: Set<number>;
  base: Set<number>;
}

function addLink(word: CrossReferenceWordLink, into: WordPositions): void {
  if (word.startPosition === undefined) return;
  if (word.mappedWords) for (const m of word.mappedWords) into.shown.add(m.positionInVerse);
  else {
    for (let p = word.startPosition; p <= (word.endPosition ?? word.startPosition); p++) {
      into.base.add(p);
    }
  }
}

/** The words of a TSK word link; `shown` empty from `mappedWords` adds nothing = verse level. */
export function wordLinkPositions(word: CrossReferenceWordLink): WordPositions | undefined {
  if (word.startPosition === undefined) return undefined;
  const positions: WordPositions = { shown: new Set(), base: new Set() };
  addLink(word, positions);
  return positions;
}

/** The words of a verse that carry TSK word links; undefined without any. */
export function linkedPositions(references: readonly CrossReference[]): WordPositions | undefined {
  let positions: WordPositions | undefined;
  for (const r of references) {
    const w = r.word;
    if (r.rating === "hide" || w?.state !== "ok" || w.startPosition === undefined) continue;
    positions ??= { shown: new Set(), base: new Set() };
    addLink(w, positions);
  }
  return positions;
}

/** Status of a tool from the queries of its chapters (one chapter, or all on screen). */
export function toolStatus(
  tool: StudyTool,
  queries: readonly { isError: boolean; isPending: boolean; data?: unknown }[],
  onlyHighlighted: boolean,
): StudyToolOptionsProps["status"] {
  const state = queries.some((q) => q.isError)
    ? "error"
    : queries.some((q) => q.isPending)
      ? "loading"
      : "idle";
  const loaded = queries.length > 0 && queries.every((q) => q.data !== undefined);
  if (tool === "similar" && loaded) {
    const data = queries.map((q) => q.data as GetSimilarVersesResponse);
    return data.every((d) => d.verses.every((v) => v.hits.length === 0)) ? "empty" : state;
  }
  if (tool === "tsk" && loaded && state !== "error") {
    const verses = queries.flatMap((q) => (q.data as GetChapterCrossReferencesResponse).verses);
    if (verses.length === 0) return "empty";
    return onlyHighlighted &&
      !verses.some((v) => v.references.some((r) => r.rating === "highlight"))
      ? "emptyHighlighted"
      : "idle";
  }
  return state;
}

export interface ChapterSidePanelOptions {
  ref: ChapterRef | null;
  /** With a left column the tool is shown there, otherwise the tools of the inline setting stand under each verse. */
  layout: ReaderLayout;
  level: number;
  canRevise: boolean;
  colRef: RefObject<HTMLDivElement | null>;
  /** The eye panel of a verse shows its original text: it lists the verse's TSK too, so the TSK is fetched. */
  eyeOriginalOpen: boolean;
  /** Book view with the original text on its pages: the tool `original` shows German and needs no original words. */
  germanOriginal?: boolean;
  /** Speaker colours are on: the eye panel needs the chapter originals for them. */
  speakerColors?: boolean;
  /** Open and hovered word; the page follows the hovered one only while the TSK stands under the verses. */
  words: WordSelectionStore;
  activeVerse: ActiveVerseStore;
  /** Tools the study sheet has opened: their chapter data is fetched although no column or row shows them. */
  sheetTools?: readonly StudyTool[];
  /** Brings a verse of the open chapter into view; default: the window scrolls to its row. Stable. */
  showVerse?: (verse: number) => void;
  /**
   * No tools under the verses: the view has no verse rows (book view). It shows several chapters, so it connects the word
   * links and the syntax index itself (`useVisibleStudy`).
   */
  noRows?: boolean;
}

/**
 * Side panel of the chapter reader: the chosen tools (TSK / Grundtext / Satzbau / Septuaginta / Ähnliche Verse), their
 * chapter data, the hover links between panel and German text and the status of the tool heads.
 *
 * In a layout with side columns the tool of each and whether it is shown are remembered in this browser
 * (`useReaderSettings`). `sideMode` is the tool of the left column. Without columns the tools of the setting
 * `uw.reader.inline` (`inlineTools`, several at once) appear under each verse in a fixed order.
 */
export function useChapterSidePanel({
  ref,
  layout,
  level,
  canRevise,
  colRef,
  eyeOriginalOpen,
  germanOriginal = false,
  speakerColors = false,
  words,
  activeVerse,
  sheetTools = NO_SHEET_TOOLS,
  showVerse = scrollToVerse,
  noRows = false,
}: ChapterSidePanelOptions) {
  const navigate = useNavigate();
  const location = useLocation();
  const {
    leftTool,
    setLeftTool,
    rightTool,
    setRightTool,
    hiddenColumns,
    setColumnHidden,
    inlineTools: storedInline,
    setInlineTools,
  } = useReaderSettings();
  const hasColumn = layout.left.length > 0;
  const leftHidden = hiddenColumns.includes("left");
  const chosenMode = hasColumn ? (leftHidden ? "off" : leftTool) : "off";
  // Septuagint (roadmap 0028.4f): OT only; a stored LXX choice shows the Grundtext in NT chapters
  const lxxAvailable = ref !== null && hasLxx(ref.bookId);
  // Satzbau (roadmap 0033.5f): books with MACULA data; a loaded chapter without any syntax hides the mode again
  const syntaxBook = ref !== null && hasSyntaxBook(ref.bookId);
  const syntax = useChapterSyntax(
    ref,
    (chosenMode === "syntax" ||
      (!hasColumn && storedInline.includes("syntax")) ||
      sheetTools.includes("syntax")) &&
      syntaxBook,
  );
  const syntaxAvailable = syntaxBook && !(syntax.isSuccess && syntax.data.verses.length === 0);
  const available = sidePanelModes(lxxAvailable, syntaxAvailable);
  const leftTools = layout.left.filter((tool) => available.includes(tool));
  const shownTool = effectiveTool(leftTool, leftTools);
  const sideMode: SidePanelMode = hasColumn ? (leftHidden ? "off" : shownTool) : "off";
  /** The tools under each verse in the order of the rows; a stored one the chapter does not have is left out, not removed. */
  const inlineTools = useMemo<readonly StudyTool[]>(
    () =>
      hasColumn || noRows
        ? NO_SHEET_TOOLS
        : INLINE_TOOL_ORDER.filter(
            (tool) =>
              storedInline.includes(tool) &&
              (tool !== "lxx" || lxxAvailable) &&
              (tool !== "syntax" || syntaxAvailable),
          ),
    [hasColumn, noRows, storedInline, lxxAvailable, syntaxAvailable],
  );
  const inlineKey = inlineTools.join(" ");
  /** Tool of the right column while it is shown. */
  const rightMode =
    layout.right.length > 0 && !hiddenColumns.includes("right") ? rightTool : undefined;
  /** In a side column (the verse pane and the link mode only exist there). */
  const inColumn = (tool: StudyTool) => sideMode === tool || rightMode === tool;
  const isShown = (tool: StudyTool) => inColumn(tool) || inlineTools.includes(tool);
  const showSyntax = isShown("syntax");
  const showTsk = inColumn("tsk");
  const showOriginal = isShown("original");
  const showSimilar = inColumn("similar");
  /** The chapter data of the tool is needed: shown in a column or rows, or opened in the study sheet. */
  const wants = (tool: StudyTool) => isShown(tool) || sheetTools.includes(tool);
  /** The references stand under each verse, not only for the active one. */
  const tskInline = inlineTools.includes("tsk");
  const [lxxForm, setLxxForm] = useLxxForm();
  const [storedEdition, setGreekEdition] = useGreekEditionFilter();
  const { data: editionCatalog } = useGreekEditions(wants("original"));
  const editionCodes = mainEditionCodes(editionCatalog);
  // a stored code the catalog does not know falls back to "Alle"; the filter never applies to the OT
  const hebrewChapter = ref !== null && ref.bookId < 40;
  const greekEdition =
    !hebrewChapter && storedEdition && editionCodes.includes(storedEdition) ? storedEdition : null;

  // TSK curation (roadmap 0024.3f): "Nur hervorgehobene" for everyone, curate mode with hidden links for curators.
  const [onlyHighlighted, setOnlyHighlighted] = useTskOnlyHighlighted();
  const [curateTsk, setCurateTsk] = useState(false);
  const [tskEditMode, setTskEditMode] = useState(false);
  const tskCurate = canRevise && curateTsk && wants("tsk");
  const crossReferences = useChapterCrossReferences(
    ref,
    wants("tsk") || eyeOriginalOpen,
    tskCurate,
    level,
  );
  // the LXX panel also needs the Hebrew word links of the chapter (no request on hover): Hebrew word -> Elb1871 German word
  const originals = useChapterOriginals(
    ref,
    (wants("original") && !germanOriginal) ||
      wants("lxx") ||
      wants("syntax") ||
      (eyeOriginalOpen && speakerColors),
  );
  // similar verses (roadmap 0027.3f): fetched only while that mode is shown
  const similar = useChapterSimilarVerses(ref, wants("similar"));
  const similarByVerse = useMemo(
    () => new Map(similar.data?.verses.map((v) => [v.verse, v])),
    [similar.data],
  );
  const lxx = useLxxChapter(ref, wants("lxx"));
  /** Hebrew word -> its Septuagint words; undefined without links from MACULA. */
  const lxxLinks = useMemo(
    () => lxxWordsOfHebrew(lxx.data?.verses ?? [], lxxForm),
    [lxx.data, lxxForm],
  );
  const lxxByVerse = useMemo(() => new Map(lxx.data?.verses.map((v) => [v.verse, v])), [lxx.data]);
  const referencesByVerse = useMemo(
    () => new Map(crossReferences.data?.verses.map((v) => [v.verse, v.references])),
    [crossReferences.data],
  );
  const originalsByVerse = useMemo(
    () => new Map(originals.data?.verses.map((v) => [v.verse, v])),
    [originals.data],
  );

  // Hover store of the syntax panel: created once, never replaced, so a syntax hover never re-renders the page
  const syntaxStoreRef = useRef<SyntaxHoverStore>(undefined);
  syntaxStoreRef.current ??= createSyntaxHoverStore();
  const syntaxStore = syntaxStoreRef.current;
  const syntaxIndex = useMemo(
    () => buildSyntaxIndex(syntax.data, originals.data),
    [syntax.data, originals.data],
  );
  useLayoutEffect(() => {
    if (!noRows) syntaxStore.setIndex(syntaxIndex);
  }, [noRows, syntaxStore, syntaxIndex]);
  useSyntaxGermanHighlight(syntaxStore, colRef, showSyntax);
  const syntaxByVerse = useMemo(
    () => new Map(syntax.data?.verses.map((v) => [v.verse, v])),
    [syntax.data],
  );
  const syntaxBookId = ref?.bookId;
  const syntaxChapter = ref?.chapter;
  const onSyntaxNavigate = useCallback(
    (target: SyntaxTarget) => {
      if (target.bibleBookId === syntaxBookId && target.chapter === syntaxChapter) {
        showVerse(target.verse);
        if (target.stepWordId !== undefined) syntaxStore.flash(target.stepWordId);
        return;
      }
      void navigate(
        {
          pathname: chapterPath({ bookId: target.bibleBookId, chapter: target.chapter }),
          hash: `#v${target.verse}`,
        },
        { state: { syntaxFlash: target.stepWordId } },
      );
    },
    [navigate, syntaxBookId, syntaxChapter, syntaxStore, showVerse],
  );
  // after a chip took the reader to another chapter: flash the word once its syntax is loaded
  const syntaxFlashId = (location.state as { syntaxFlash?: number } | null)?.syntaxFlash;
  const flashedLocation = useRef<string>(undefined);
  const syntaxLoaded = showSyntax && syntax.isSuccess && originals.isSuccess;
  useEffect(() => {
    if (syntaxFlashId === undefined || !syntaxLoaded || flashedLocation.current === location.key) {
      return;
    }
    flashedLocation.current = location.key;
    const verse = syntaxStore.index().verseOf.get(syntaxFlashId);
    if (verse !== undefined) scrollToVerse(verse);
    syntaxStore.flash(syntaxFlashId);
  }, [syntaxFlashId, syntaxLoaded, location.key, syntaxStore]);

  /** Words carrying TSK word links per verse (reader marker, roadmap 0024.5f). */
  const tskLinkedWords = useMemo(
    () =>
      new Map(
        (crossReferences.data?.verses ?? []).flatMap((v) => {
          const words = linkedPositions(v.references);
          return words ? [[v.verse, words] as const] : [];
        }),
      ),
    [crossReferences.data],
  );
  /** Hovered TSK pill with a word link: its words are marked in the verse text (and the other way round below). */
  const [hoveredPill, setHoveredPill] = useState<{ verse: number; word: CrossReferenceWordLink }>();
  const onHoverReference = useCallback((verse: number, r: CrossReference | undefined) => {
    setHoveredPill(r?.word?.state === "ok" ? { verse, word: r.word } : undefined);
  }, []);
  /**
   * Hovered similar-verse hit (roadmap 0027.4f): its Elb1871 source positions are marked in the verse text like a pill's
   * words. Tied to the chapter and mode it was hovered in: clicking a hit or pressing `G` unmounts the row without a
   * mouseleave, and a stale hit must neither mark a verse of the next chapter nor hide the TSK pill marking.
   */
  const similarKey = showSimilar && ref ? `${ref.bookId}:${ref.chapter}` : null;
  const [hoveredSimilarRaw, setHoveredSimilar] = useState<{
    key: string | null;
    verse: number;
    positions: number[];
  }>();
  const onHoverSimilar = useCallback(
    (verse: number, hit: SimilarVerseHit | undefined) => {
      setHoveredSimilar(
        hit?.sourcePositions?.length
          ? { key: similarKey, verse, positions: hit.sourcePositions }
          : undefined,
      );
    },
    [similarKey],
  );
  const hoveredSimilar =
    similarKey !== null && hoveredSimilarRaw?.key === similarKey ? hoveredSimilarRaw : undefined;
  /** Positions of the words of the hovered pill or similar hit: shown positions (revised verse) and Elb1871 base positions. */
  const pillWords = useMemo(() => {
    if (hoveredSimilar) {
      return {
        verse: hoveredSimilar.verse,
        shown: new Set<number>(),
        base: new Set(hoveredSimilar.positions),
      };
    }
    const positions = hoveredPill && wordLinkPositions(hoveredPill.word);
    return hoveredPill && positions ? { verse: hoveredPill.verse, ...positions } : undefined;
  }, [hoveredPill, hoveredSimilar]);
  const needsLinks = wants("original") || wants("lxx") || wants("syntax");
  // Links between German and original words, for the marks of both and for a click on an original word
  useLayoutEffect(() => {
    if (!noRows) words.setLinks(needsLinks ? originals.data?.verses : undefined, showOriginal);
  }, [noRows, words, originals.data, showOriginal, needsLinks]);
  const wantsLxx = wants("lxx");
  useLayoutEffect(() => {
    if (!noRows) words.setLxxLinks(wantsLxx ? lxxLinks : undefined);
  }, [noRows, words, wantsLxx, lxxLinks]);
  /** Hovered or focused LXX word (roadmap 0028.10f): marks the German words of its linked Hebrew words. */
  const onHoverLxxWord = useCallback(
    (verse: number, lxxWordId: number | undefined) =>
      words.hoverOriginals(
        lxxWordId === undefined ? [] : lxxHebrewWordIds(lxxByVerse.get(verse), lxxWordId),
      ),
    [words, lxxByVerse],
  );

  // Another tool or a hidden column changes the row heights: keep the active verse where it is, or, while it is off the
  // screen, the first verse below the sticky head.
  const scrollAnchor = useRef<{ row: Element; top: number }>(undefined);
  const keepPlace = useCallback(() => {
    const rows = Array.from(colRef.current?.querySelectorAll(".verse-row") ?? []);
    const visible = rows.filter((r) => {
      const { top, bottom } = r.getBoundingClientRect();
      const head = Number.parseFloat(getComputedStyle(r).scrollMarginTop) || 0;
      return bottom > head && top < window.innerHeight;
    });
    const row = visible.find((r) => r.id === `v${activeVerse.verse()}`) ?? visible[0];
    scrollAnchor.current = row ? { row, top: row.getBoundingClientRect().top } : undefined;
    words.hoverOriginals([]);
    syntaxStore.hover(undefined);
  }, [colRef, words, syntaxStore, activeVerse]);
  const changeSideMode = useCallback(
    (next: SidePanelMode) => {
      if (next === sideMode) return;
      keepPlace();
      if (next === "off") setColumnHidden("left", true);
      else {
        setLeftTool(next);
        setColumnHidden("left", false);
      }
    },
    [sideMode, keepPlace, setLeftTool, setColumnHidden],
  );
  /** Switches a tool under the verses on or off; the active verse stays where it is. */
  const setInline = useCallback(
    (tool: StudyTool, on: boolean) => {
      if (inlineTools.includes(tool) === on) return;
      keepPlace();
      setInlineTools(on ? [...storedInline, tool] : storedInline.filter((t) => t !== tool));
    },
    [inlineTools, storedInline, keepPlace, setInlineTools],
  );
  /** Hides a side column or shows it again with the tool it had. */
  const toggleColumn = (column: ReaderSide) => {
    keepPlace();
    setColumnHidden(column, !hiddenColumns.includes(column));
  };
  /**
   * `G`: the next tool of the left column (a hidden one appears again first). Under the verses: from none to the first
   * tool, tool by tool, after the last one none; several at once count as none.
   */
  const nextMode = () => {
    if (!hasColumn) {
      keepPlace();
      const current = inlineTools.length === 1 ? (inlineTools[0] as StudyTool) : "off";
      const next = nextSidePanelMode(current, lxxAvailable, syntaxAvailable);
      setInlineTools(next === "off" ? [] : [next]);
    } else if (leftHidden) toggleColumn("left");
    else changeSideMode(nextTool(shownTool, leftTools));
  };

  const statusOf = (tool: StudyTool) =>
    toolStatus(
      tool,
      {
        original: [originals],
        syntax: [syntax, originals],
        lxx: [lxx],
        similar: [similar],
        tsk: [crossReferences],
        // `ChapterPlaces` loads its data and shows the status itself
        places: [],
      }[tool],
      onlyHighlighted,
    );
  const retry = (tool: StudyTool) =>
    void {
      tsk: () => crossReferences.refetch(),
      similar: () => similar.refetch(),
      lxx: () => lxx.refetch(),
      syntax: () => Promise.all([syntax.refetch(), originals.refetch()]),
      original: () => originals.refetch(),
      places: () => undefined,
    }[tool]();
  /** The content can be shown: the chapter data its tool needs has arrived. */
  const isReady = (tool: StudyTool) =>
    tool === "tsk"
      ? crossReferences.data !== undefined
      : tool === "similar"
        ? similar.data !== undefined
        : tool === "lxx"
          ? lxx.data !== undefined
          : originals.data !== undefined && (tool !== "syntax" || syntax.data !== undefined);
  const columnTools = [sideMode, rightMode].filter(
    (tool): tool is StudyTool => tool !== undefined && tool !== "off",
  );
  /**
   * Tools shown in the rows of the verses, once their data is there, in the order of the rows. With columns the tool of
   * each column; Ähnlich and Orte stand in a pane there.
   */
  const rowTools: readonly VerseTool[] = hasColumn
    ? columnTools.filter((tool): tool is VerseTool => !standsInPane(tool) && isReady(tool))
    : inlineTools.filter((tool): tool is VerseTool => isReady(tool));

  const readyKey = rowTools.join(" ");
  // The rows change twice while the data of a tool is still loading: with the switch and when the data arrives
  const shownTools = hasColumn ? columnTools : inlineTools;
  const loading = shownTools.some((tool) => statusOf(tool) === "loading");
  // another chapter: a place kept for a switch in the last one no longer counts
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs for every chapter change
  useLayoutEffect(() => {
    scrollAnchor.current = undefined;
  }, [ref?.bookId, ref?.chapter]);
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs once per switch (also of the right column) and once for its data
  useLayoutEffect(() => {
    const anchor = scrollAnchor.current;
    if (!anchor) return;
    if (!loading) scrollAnchor.current = undefined;
    if (!anchor.row.isConnected) return;
    const delta = anchor.row.getBoundingClientRect().top - anchor.top;
    if (delta !== 0) window.scrollBy(0, delta);
  }, [sideMode, rightMode, inlineKey, loading, readyKey]);
  useEffect(() => {
    if (!loading) return;
    // scrolled meanwhile: that place counts
    const onScroll = () => {
      const anchor = scrollAnchor.current;
      if (anchor) anchor.top = anchor.row.getBoundingClientRect().top;
    };
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => window.removeEventListener("scroll", onScroll);
  }, [loading]);
  return {
    sideMode,
    germanOriginal,
    changeSideMode,
    inlineTools,
    setInline,
    nextMode,
    toggleColumn,
    leftTools,
    rightMode,
    setRightTool,
    rowTools,
    columns: readerColumns(layout, hiddenColumns),
    lxxAvailable,
    syntaxAvailable,
    showTsk,
    showSyntax,
    tskInline,
    statusOf,
    retry,
    isReady,
    lxxForm,
    setLxxForm,
    edition: {
      value: greekEdition,
      codes: editionCodes,
      onChange: setGreekEdition,
      disabled: hebrewChapter,
    },
    greekEdition,
    onlyHighlighted,
    setOnlyHighlighted,
    curateTsk,
    setCurateTsk,
    tskEditMode,
    setTskEditMode,
    tskCurate,
    crossReferences,
    referencesByVerse,
    tskLinkedWords,
    onHoverReference,
    pillWords,
    originals,
    originalsByVerse,
    similarByVerse,
    onHoverSimilar,
    syntax,
    syntaxByVerse,
    syntaxStore,
    onSyntaxNavigate,
    lxxByVerse,
    /** The shown Septuagint words carry links from MACULA, which must be named. */
    lxxHasMacula: lxxLinks !== undefined,
    /** The Septuagint is shown with only our few confirmed links (readers do not get those of MACULA yet). */
    fewLxxLinks: wantsLxx && !!lxx.data?.verses.length && lxxLinks === undefined,
    onHoverLxxWord,
  };
}
