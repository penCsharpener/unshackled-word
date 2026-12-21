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
import { hasLxx, lxxHebrewWordIds, useLxxForm } from "@/lib/bible/lxx";
import { useGreekEditions } from "@/lib/bible/queries";
import {
  isPaneTool,
  type ReaderLayout,
  type ReaderSide,
  readerColumns,
  type StudyTool,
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
  SimilarVerseHit,
  SyntaxTarget,
} from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import type { SidePanelRailProps } from "./SidePanelRail";
import { useTskFlash } from "./useTskFlash";

const NO_SHEET_TOOLS: readonly StudyTool[] = [];

/** Scrolls a verse of the open chapter into view (smooth unless the reader prefers reduced motion). */
export function scrollToVerse(verse: number) {
  const reduce = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;
  document
    .getElementById(`v${verse}`)
    ?.scrollIntoView?.({ behavior: reduce ? "auto" : "smooth", block: "center" });
}

export interface ChapterSidePanelOptions {
  ref: ChapterRef | null;
  /** With a left column the tool is shown there, otherwise under each verse (inline mode). */
  layout: ReaderLayout;
  level: number;
  canRevise: boolean;
  colRef: RefObject<HTMLDivElement | null>;
  /** The eye panel of a verse shows its original text: it lists the verse's TSK too, so the TSK is fetched. */
  eyeOriginalOpen: boolean;
  /** Open and hovered word; the page follows the hovered one only while the TSK stands under the verses. */
  words: WordSelectionStore;
  activeVerse: ActiveVerseStore;
  /** Tools the study sheet has opened: their chapter data is fetched although no column or row shows them. */
  sheetTools?: readonly StudyTool[];
}

/**
 * Side panel of the chapter reader: the chosen mode (TSK / Grundtext / Satzbau / Septuaginta / Ähnliche Verse / aus), its
 * chapter data, the hover links between panel and German text and the status line of the rail.
 *
 * In a layout with side columns the tool of each and whether it is shown are remembered in this browser
 * (`useReaderSettings`). `sideMode` is the tool of the left column. Otherwise the same content appears under each verse; that mode starts "aus" on every page load
 * (just the German text) and is not stored, so a phone never inherits the desktop choice.
 */
export function useChapterSidePanel({
  ref,
  layout,
  level,
  canRevise,
  colRef,
  eyeOriginalOpen,
  words,
  activeVerse,
  sheetTools = NO_SHEET_TOOLS,
}: ChapterSidePanelOptions) {
  const navigate = useNavigate();
  const location = useLocation();
  const { leftTool, setLeftTool, rightTool, setRightTool, hiddenColumns, setColumnHidden } =
    useReaderSettings();
  const [inlineMode, setInlineMode] = useState<SidePanelMode>("off");
  const hasColumn = layout.left.length > 0;
  const leftHidden = hiddenColumns.includes("left");
  const chosenMode = hasColumn ? (leftHidden ? "off" : leftTool) : inlineMode;
  // Septuagint (roadmap 0028.4f): OT only; a stored LXX choice shows the Grundtext in NT chapters
  const lxxAvailable = ref !== null && hasLxx(ref.bookId);
  // Satzbau (roadmap 0033.5f): books with MACULA data; a loaded chapter without any syntax hides the mode again
  const syntaxBook = ref !== null && hasSyntaxBook(ref.bookId);
  const syntax = useChapterSyntax(
    ref,
    (chosenMode === "syntax" || sheetTools.includes("syntax")) && syntaxBook,
  );
  const syntaxAvailable = syntaxBook && !(syntax.isSuccess && syntax.data.verses.length === 0);
  const available = sidePanelModes(lxxAvailable, syntaxAvailable);
  const leftTools = layout.left.filter((tool) => available.includes(tool));
  const shownTool = effectiveTool(leftTool, leftTools);
  const sideMode: SidePanelMode = hasColumn
    ? leftHidden
      ? "off"
      : shownTool
    : inlineMode === "off"
      ? "off"
      : effectiveTool(
          inlineMode,
          available.filter((mode) => mode !== "off"),
        );
  /** Tool of the right column while it is shown. */
  const rightMode =
    layout.right.length > 0 && !hiddenColumns.includes("right") ? rightTool : undefined;
  const isShown = (tool: StudyTool) => sideMode === tool || rightMode === tool;
  const showSyntax = isShown("syntax");
  const showTsk = isShown("tsk");
  const showOriginal = isShown("original");
  const showSimilar = isShown("similar");
  /** The chapter data of the tool is needed: shown in a column or rows, or opened in the study sheet. */
  const wants = (tool: StudyTool) => isShown(tool) || sheetTools.includes(tool);
  /** The references stand under each verse, not only for the active one. */
  const tskInline = !hasColumn && showTsk;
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
  const originals = useChapterOriginals(ref, wants("original") || wants("lxx") || wants("syntax"));
  // similar verses (roadmap 0027.3f): fetched only while that mode is shown
  const similar = useChapterSimilarVerses(ref, wants("similar"));
  const similarByVerse = useMemo(
    () => new Map(similar.data?.verses.map((v) => [v.verse, v])),
    [similar.data],
  );
  const lxx = useLxxChapter(ref, wants("lxx"));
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
  useLayoutEffect(() => syntaxStore.setIndex(syntaxIndex), [syntaxStore, syntaxIndex]);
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
        scrollToVerse(target.verse);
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
    [navigate, syntaxBookId, syntaxChapter, syntaxStore],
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

  /**
   * Words carrying TSK word links per verse (reader marker, roadmap 0024.5f): `shown` = positions in the shown verse
   * (from `mappedWords` on a revised verse; an empty list adds nothing = verse level), `base` = Elb1871 positions.
   */
  const tskLinkedWords = useMemo(() => {
    const byVerse = new Map<number, { shown: Set<number>; base: Set<number> }>();
    for (const v of crossReferences.data?.verses ?? []) {
      for (const r of v.references) {
        const w = r.word;
        if (r.rating === "hide" || w?.state !== "ok" || w.startPosition === undefined) continue;
        let entry = byVerse.get(v.verse);
        if (!entry) {
          entry = { shown: new Set(), base: new Set() };
          byVerse.set(v.verse, entry);
        }
        if (w.mappedWords) {
          for (const m of w.mappedWords) entry.shown.add(m.positionInVerse);
        } else {
          for (let p = w.startPosition; p <= (w.endPosition ?? w.startPosition); p++) {
            entry.base.add(p);
          }
        }
      }
    }
    return byVerse;
  }, [crossReferences.data]);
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
    const word = hoveredPill?.word;
    if (!hoveredPill || !word || word.startPosition === undefined) return undefined;
    const shown = new Set<number>();
    const base = new Set<number>();
    if (word.mappedWords) for (const m of word.mappedWords) shown.add(m.positionInVerse);
    else
      for (let p = word.startPosition; p <= (word.endPosition ?? word.startPosition); p++)
        base.add(p);
    return { verse: hoveredPill.verse, shown, base };
  }, [hoveredPill, hoveredSimilar]);
  // In a pane the links follow the hovered word themselves (`VerseStudyPane`), without the page
  const wordFlash = useTskFlash({
    words,
    bookId: ref?.bookId ?? 0,
    chapter: ref?.chapter ?? 0,
    level,
    enabled: tskInline && ref !== null,
    referencesByVerse,
  });

  const needsLinks = wants("original") || wants("lxx") || wants("syntax");
  // Links between German and original words, for the marks of both and for a click on an original word
  useLayoutEffect(
    () => words.setLinks(needsLinks ? originals.data?.verses : undefined, showOriginal),
    [words, originals.data, showOriginal, needsLinks],
  );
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
      if (!hasColumn) setInlineMode(next);
      else if (next === "off") setColumnHidden("left", true);
      else {
        setLeftTool(next);
        setColumnHidden("left", false);
      }
    },
    [sideMode, hasColumn, keepPlace, setLeftTool, setColumnHidden],
  );
  /** Hides a side column or shows it again with the tool it had. */
  const toggleColumn = (column: ReaderSide) => {
    keepPlace();
    setColumnHidden(column, !hiddenColumns.includes(column));
  };
  /** `G`: the next tool of the left column (a hidden one appears again first), else the next one under the verses. */
  const nextMode = () => {
    if (!hasColumn) changeSideMode(nextSidePanelMode(sideMode, lxxAvailable, syntaxAvailable));
    else if (leftHidden) toggleColumn("left");
    else changeSideMode(nextTool(shownTool, leftTools));
  };

  const statusOf = (tool: StudyTool): SidePanelRailProps["status"] => {
    const state = (...queries: { isError: boolean; isPending: boolean }[]) =>
      queries.some((q) => q.isError)
        ? "error"
        : queries.some((q) => q.isPending)
          ? "loading"
          : "idle";
    switch (tool) {
      case "original":
        return state(originals);
      case "syntax":
        return state(syntax, originals);
      case "lxx":
        return state(lxx);
      case "similar":
        return similar.data?.verses.every((v) => v.hits.length === 0) ? "empty" : state(similar);
      case "tsk": {
        const chapterVerses = crossReferences.data?.verses;
        if (!chapterVerses || crossReferences.isError) return state(crossReferences);
        if (chapterVerses.length === 0) return "empty";
        return onlyHighlighted &&
          !chapterVerses.some((v) => v.references.some((r) => r.rating === "highlight"))
          ? "emptyHighlighted"
          : "idle";
      }
    }
  };
  // The rows change twice while the data of a tool is still loading: with the switch and when the data arrives
  const loading = sideMode !== "off" && statusOf(sideMode) === "loading";
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs once per switch and once for its data
  useLayoutEffect(() => {
    const anchor = scrollAnchor.current;
    if (!anchor) return;
    if (!loading) scrollAnchor.current = undefined;
    const delta = anchor.row.getBoundingClientRect().top - anchor.top;
    if (delta !== 0) window.scrollBy(0, delta);
  }, [sideMode, loading]);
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
  const retry = (tool: StudyTool) =>
    void {
      tsk: () => crossReferences.refetch(),
      similar: () => similar.refetch(),
      lxx: () => lxx.refetch(),
      syntax: () => Promise.all([syntax.refetch(), originals.refetch()]),
      original: () => originals.refetch(),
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
  /** Tool shown in the rows of the verses, once its data is there; the others stand in a pane for the active verse. */
  const rowTool =
    sideMode !== "off" && isReady(sideMode) && !(hasColumn && isPaneTool(sideMode))
      ? sideMode
      : undefined;

  return {
    sideMode,
    changeSideMode,
    nextMode,
    toggleColumn,
    leftTools,
    rightMode,
    setRightTool,
    rowTool,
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
    wordFlash,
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
    onHoverLxxWord,
  };
}
