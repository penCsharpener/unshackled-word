import { memo } from "react";
import { useTranslation } from "react-i18next";
import { type DockTool, StudyDock } from "@/components/StudyDock";
import type { StudyTool } from "@/lib/bible/readerLayout";
import type { StudySheetStore } from "@/lib/bible/studySheet";

export interface ReaderDockProps {
  /** Neighbouring chapters (path and name); scalars, so that the memo holds. Absent at the ends of the Bible. */
  previousPath?: string;
  previousLabel?: string;
  nextPath?: string;
  nextLabel?: string;
  store: StudySheetStore;
  /** Tools shown under each verse (a new array only when the set changes, so the memo holds); they get a dot. */
  inlineTools: readonly StudyTool[];
  /** Satzbau is offered where the book has MACULA data. */
  syntaxAvailable: boolean;
  /** Book view with the original text on its pages: the tool `original` holds German and is named so. */
  germanOriginal?: boolean;
}

/**
 * The dock of the reader: chapter arrows and one button per tool (at most six; the LXX is a tab inside Grundtext). A tap
 * opens the study sheet for the active verse on that tool. Memoised, the page re-renders on every word hover.
 */
export const ReaderDock = memo(function ReaderDock({
  previousPath,
  previousLabel,
  nextPath,
  nextLabel,
  store,
  inlineTools,
  syntaxAvailable,
  germanOriginal = false,
}: ReaderDockProps) {
  const { t } = useTranslation();
  const tools: DockTool[] = [
    {
      key: "tsk",
      label: t("bible.sidePanel.tab.tsk"),
      icon: "link",
      on: inlineTools.includes("tsk"),
    },
    {
      key: "original",
      label: t(germanOriginal ? "bible.sidePanel.tab.german" : "bible.sidePanel.tab.original"),
      icon: "text",
      // the LXX is a sub-tab of the Grundtext
      on: inlineTools.includes("original") || inlineTools.includes("lxx"),
    },
    ...(syntaxAvailable
      ? [
          {
            key: "syntax",
            label: t("bible.sidePanel.tab.syntax"),
            icon: "tree",
            on: inlineTools.includes("syntax"),
          } as const,
        ]
      : []),
    {
      key: "similar",
      label: t("bible.sidePanel.tab.similar"),
      icon: "similar",
      on: inlineTools.includes("similar"),
    },
    { key: "places", label: t("bible.sidePanel.tab.places"), icon: "place" },
  ];
  return (
    <StudyDock
      label={t("bible.dock.label")}
      previous={
        previousPath && previousLabel ? { path: previousPath, label: previousLabel } : undefined
      }
      next={nextPath && nextLabel ? { path: nextPath, label: nextLabel } : undefined}
      tools={tools}
      onTool={(key) => store.open(key as StudyTool)}
    />
  );
});
