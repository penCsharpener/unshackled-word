import type { ReactNode } from "react";
import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Switch } from "@/components/Switch";
import type { ActiveVerseStore } from "@/lib/bible/activeVerse";
import type { OriginalSelectHandler } from "@/lib/bible/originalMark";
import { isPaneTool, type PaneTool, type StudyTool } from "@/lib/bible/readerLayout";
import type { SpeakerSetting } from "@/lib/bible/speakerSetting";
import type { SpeakerStore } from "@/lib/bible/speakers";
import type { BibleStructureBook, ChapterRef } from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import { ChapterPlaces } from "./ChapterPlaces";
import { MaculaFooter } from "./MaculaFooter";
import { StudyToolHead } from "./StudyToolHead";
import type { useChapterSidePanel } from "./useChapterSidePanel";
import type { TskTools } from "./VerseReferences";
import { VerseSide } from "./VerseSide";
import { VerseStudyPane } from "./VerseStudyPane";

const NO_IDS: ReadonlySet<number> = new Set();

export interface StudyViewsOptions {
  side: ReturnType<typeof useChapterSidePanel>;
  chapter: ChapterRef | null;
  /** e.g. "Philipper 4" */
  chapterLabel: string;
  level: number;
  books?: BibleStructureBook[];
  words: WordSelectionStore;
  activeVerse: ActiveVerseStore;
  signedIn: boolean;
  canRevise: boolean;
  /** Stable. */
  selectOriginal: OriginalSelectHandler;
  /** A verse chosen in "Orte": it becomes the active one and comes into view. Stable. */
  onVerse: (verse: number, inSheet: boolean) => void;
  /** Note on a verse; absent = no note buttons. Stable. */
  onNote?: (verse: number) => void;
  /** Link mode of the TSK panel; absent where references cannot be placed on words. */
  link?: {
    on: boolean;
    setOn: (on: boolean) => void;
    selection: { verse: number; keys: string[] } | undefined;
    verseLink: TskTools["link"];
  };
  /** Original words matched by the marked search, per verse. */
  searchIds?: ReadonlyMap<number, ReadonlySet<number>>;
  /** Columns: their head is the variant `column`. */
  hasColumn: boolean;
  /** The verses have rows of their own: the sheet offers to show a tool under them. */
  inlineSwitch: boolean;
  /** Speaker colours of the original words. */
  speakers: { store: SpeakerStore; setting: SpeakerSetting };
  /** Book view with `side.germanOriginal`: the German words of a verse of the chapter. */
  germanOf?: (verse: number) => ReactNode;
}

/** The study tools of the active verse as the side columns and the study sheet show them, for both reader views. */
export function useStudyViews({
  side,
  chapter: ref,
  chapterLabel,
  level,
  books,
  words,
  activeVerse,
  signedIn,
  canRevise,
  selectOriginal,
  onVerse,
  onNote,
  link,
  searchIds,
  hasColumn,
  inlineSwitch,
  speakers,
  germanOf,
}: StudyViewsOptions) {
  const { t } = useTranslation();
  const { onlyHighlighted, tskCurate, tskEditMode, onHoverReference } = side;
  const verseLink = link?.verseLink;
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
  const toolHead = (tool: StudyTool) =>
    ref && (
      <StudyToolHead
        tool={tool}
        variant={hasColumn ? "column" : "inline"}
        side={side}
        bookId={ref.bookId}
        signedIn={signedIn}
        canRevise={canRevise}
        // shows the effective state: on while Ctrl is held or a selection is pending
        linkMode={link && { checked: link.on, onChange: link.setOn }}
      />
    );
  const pane = (tool: PaneTool, inSheet = false) => {
    if (!ref) return null;
    if (tool === "places") {
      return (
        <ChapterPlaces
          bookId={ref.bookId}
          chapter={ref.chapter}
          chapterLabel={chapterLabel}
          onVerse={onVerse}
          inSheet={inSheet}
        />
      );
    }
    return (
      <VerseStudyPane
        tool={tool}
        activeVerse={activeVerse}
        words={words}
        bookId={ref.bookId}
        chapter={ref.chapter}
        level={level}
        chapterLabel={chapterLabel}
        books={books}
        ready={side.isReady(tool)}
        referencesByVerse={side.referencesByVerse}
        tsk={tskTools}
        linkSelection={link?.selection}
        similarByVerse={side.similarByVerse}
        onHoverSimilar={side.onHoverSimilar}
        onNote={onNote}
        inSheet={inSheet}
      />
    );
  };
  /** What the study sheet shows for a tool: its head with the options and status, then the content for the verse. */
  const renderSheetTool = (tool: StudyTool, verse: number) =>
    ref && (
      <>
        {inlineSwitch && tool !== "places" && (
          <Switch
            checked={side.inlineTools.includes(tool)}
            onCheckedChange={(on) => side.setInline(tool, on)}
            className="self-start"
          >
            {t("bible.inline.show")}
          </Switch>
        )}
        {/* Orte has neither options nor a status of its own there */}
        {tool !== "places" && toolHead(tool)}
        {isPaneTool(tool)
          ? pane(tool, true)
          : (side.isReady(tool) || (tool === "original" && side.germanOriginal)) && (
              // the sheet stands outside the chapter, so it carries the colours itself
              <div data-speakers={speakers.setting === "off" ? undefined : speakers.setting}>
                <VerseSide
                  mode={tool}
                  verse={verse}
                  bookId={ref.bookId}
                  chapter={ref.chapter}
                  reference={`${chapterLabel},${verse}`}
                  books={books}
                  words={words}
                  original={side.originalsByVerse.get(verse)}
                  language={side.originals.data?.language ?? "greek"}
                  lexicon={side.originals.data?.lexicon}
                  onSelectOriginal={selectOriginal}
                  searchIds={searchIds?.get(verse) ?? NO_IDS}
                  edition={side.greekEdition}
                  german={side.germanOriginal ? germanOf?.(verse) : undefined}
                  syntax={side.syntaxByVerse.get(verse)}
                  syntaxStore={side.syntaxStore}
                  onSyntaxNavigate={side.onSyntaxNavigate}
                  lxx={side.lxxByVerse.get(verse)}
                  lxxForm={side.lxxForm}
                  onHoverLxxWord={side.onHoverLxxWord}
                  speakers={speakers.store}
                />
                {tool === "lxx" && side.lxxHasMacula && (
                  <MaculaFooter tool="lxx" language="hebrew" />
                )}
              </div>
            )}
      </>
    );
  return { tskTools, toolHead, pane, renderSheetTool };
}
