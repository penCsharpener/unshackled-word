import { type ReactNode, type Ref, use, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Icon } from "@/components/Icon";
import { StudySheet } from "@/components/StudySheet";
import { type TabItem, Tabs } from "@/components/Tabs";
import type { ActiveVerseStore } from "@/lib/bible/activeVerse";
import { useLightTheme } from "@/lib/bible/lightSurfaces";
import type { StudyTool } from "@/lib/bible/readerLayout";
import { type SheetTab, type StudySheetStore, useStudySheet } from "@/lib/bible/studySheet";
import { StudyToolContext } from "./StudyToolContext";

export interface ReaderSheetProps {
  id: string;
  /** accessible name */
  label: string;
  store: StudySheetStore;
  activeVerse: ActiveVerseStore;
  /** e.g. "Philipper 4" */
  chapterLabel: string;
  lxxAvailable: boolean;
  /** Book view with the original text on its pages: the tool `original` holds German and is named so. */
  germanOriginal?: boolean;
  syntaxAvailable: boolean;
  /** Content of the Wort tab; absent while no word is open. */
  word?: ReactNode;
  onClose: () => void;
  /** Steps the active verse; stable. */
  onStepVerse: (step: -1 | 1) => void;
  /** Starts a note on the verse; stable. Absent = no note button. */
  onNote?: (verse: number) => void;
  ref?: Ref<HTMLDivElement>;
}

/** The tab a sheet tab belongs to: the LXX is a sub-tab of the Grundtext. */
const tabKey = (tab: SheetTab): string => (tab === "lxx" ? "original" : tab);

/**
 * The study sheet of the reader below 80rem: tabs Wort, Verweise, Grundtext (with the LXX as a sub-tab where the book
 * has a Septuagint), Satzbau and Ähnlich for the active verse, and Orte for the chapter. State is in the `StudySheetStore`, so a tab change re-renders
 * only the sheet.
 */
export function ReaderSheet({
  id,
  label,
  store,
  activeVerse,
  chapterLabel,
  lxxAvailable,
  germanOriginal = false,
  syntaxAvailable,
  word,
  onClose,
  onStepVerse,
  onNote,
  ref,
}: ReaderSheetProps) {
  const { t } = useTranslation();
  const { tab, view } = useStudySheet(store);
  const verse = useSyncExternalStore(activeVerse.subscribe, activeVerse.verse);
  const originalLabel = germanOriginal
    ? "bible.sidePanel.tab.german"
    : "bible.sidePanel.tab.original";
  const tabs: TabItem[] = [
    { key: "word", label: t("bible.studySheet.word") },
    { key: "tsk", label: t("bible.sidePanel.tab.tsk") },
    { key: "original", label: t(originalLabel) },
    ...(syntaxAvailable ? [{ key: "syntax", label: t("bible.sidePanel.tab.syntax") }] : []),
    { key: "similar", label: t("bible.sidePanel.tab.similar") },
    { key: "places", label: t("bible.sidePanel.tab.places") },
  ];
  const grundtext = tab === "original" || tab === "lxx";
  return (
    <StudySheet
      ref={ref}
      id={id}
      label={label}
      title={`${chapterLabel},${verse}`}
      view={view}
      onViewChange={(next) => store.setView(next)}
      onClose={onClose}
      step={{
        previousLabel: t("bible.studySheet.previousVerse"),
        nextLabel: t("bible.studySheet.nextVerse"),
        hasPrevious: activeVerse.neighbour(-1) !== undefined,
        hasNext: activeVerse.neighbour(1) !== undefined,
        onStep: onStepVerse,
      }}
      tabs={tabs}
      activeTab={tabKey(tab)}
      onTabChange={(key) => store.setTab(key as SheetTab)}
      actions={
        onNote && (
          <Button
            variant="ghost"
            size="sm"
            className="size-10 text-fg-muted"
            aria-label={t("notes.addVerse", { verse })}
            title={t("notes.addVerse", { verse })}
            onClick={() => onNote(verse)}
          >
            <Icon name="noteAdd" size="md" />
          </Button>
        )
      }
    >
      {tab === "word" ? (
        (word ?? <p className="text-sm text-fg-muted">{t("bible.studySheet.wordHint")}</p>)
      ) : grundtext && lxxAvailable ? (
        <Tabs
          label={t("bible.studySheet.subTabs")}
          idPrefix={`${id}-text`}
          tabs={[
            { key: "original", label: t(originalLabel) },
            { key: "lxx", label: t("bible.sidePanel.tab.lxx") },
          ]}
          active={tab}
          onChange={(key) => store.setTab(key as SheetTab)}
        >
          <ToolContent tool={tab as StudyTool} activeVerse={activeVerse} />
        </Tabs>
      ) : (
        <ToolContent tool={tab} activeVerse={activeVerse} />
      )}
    </StudySheet>
  );
}

/** Options, status and content of one tool for the active verse, from the page (`StudyToolContext`). */
function ToolContent({ tool, activeVerse }: { tool: StudyTool; activeVerse: ActiveVerseStore }) {
  const render = use(StudyToolContext);
  const verse = useSyncExternalStore(activeVerse.subscribe, activeVerse.verse);
  const theme = useLightTheme(tool);
  const content = render?.(tool, verse) ?? null;
  // light up to the edges of the sheet, below its tabs
  return theme ? (
    <div data-theme={theme} className="study-sheet-light">
      {content}
    </div>
  ) : (
    content
  );
}
