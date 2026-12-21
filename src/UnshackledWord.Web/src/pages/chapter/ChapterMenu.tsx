import { memo } from "react";
import { useTranslation } from "react-i18next";
import { HeaderMenu, type HeaderMenuItem } from "@/components/HeaderMenu";
import { INLINE_TOOL_ORDER, type StudyTool } from "@/lib/bible/readerLayout";

export interface ChapterMenuProps {
  onNote: () => void;
  /** Reading progress on or off; absent for anonymous readers. */
  tracking?: { value: boolean; onChange: (value: boolean) => void };
  /** "KI neu" for the whole chapter; absent unless the user may revise. */
  onAiRedo?: () => void;
  /**
   * The tools under each verse, one switch each (`inline`: the ones that are on). Only passed where the reader has no
   * left column with tabs and no dock, i.e. from 64rem to 80rem.
   */
  tools?: {
    inline: readonly StudyTool[];
    onChange: (tool: StudyTool, on: boolean) => void;
    lxxAvailable: boolean;
    syntaxAvailable: boolean;
  };
}

function DotsIcon() {
  return (
    <svg aria-hidden="true" viewBox="0 0 24 24" className="size-5" fill="currentColor">
      <circle cx="5" cy="12" r="1.8" />
      <circle cx="12" cy="12" r="1.8" />
      <circle cx="19" cy="12" r="1.8" />
    </svg>
  );
}

/**
 * The "⋯" menu beside the chapter heading: note on the chapter, reading progress (signed in), "KI neu" (maintainer)
 * and, where the left column is missing, the tools under each verse. Memoised: the page re-renders on every word
 * hover, the props stay the same.
 */
export const ChapterMenu = memo(function ChapterMenu({
  onNote,
  tracking,
  onAiRedo,
  tools,
}: ChapterMenuProps) {
  const { t } = useTranslation();
  const items: HeaderMenuItem[] = [{ key: "note", label: t("notes.addChapter"), onSelect: onNote }];
  if (tracking) {
    items.push({
      key: "tracking",
      label: t("reading.tracking"),
      role: "menuitemcheckbox",
      checked: tracking.value,
      onSelect: () => tracking.onChange(!tracking.value),
    });
  }
  if (onAiRedo) items.push({ key: "ai", label: t("agent.chapter.aiRedo"), onSelect: onAiRedo });
  if (tools) {
    const section = t("bible.inline.show");
    // the order of the rows under a verse
    for (const tool of INLINE_TOOL_ORDER) {
      if (
        (tool === "lxx" && !tools.lxxAvailable) ||
        (tool === "syntax" && !tools.syntaxAvailable)
      ) {
        continue;
      }
      const on = tools.inline.includes(tool);
      items.push({
        key: `tool-${tool}`,
        section,
        label: t(`bible.sidePanel.tab.${tool}`),
        role: "menuitemcheckbox",
        checked: on,
        keepOpen: true,
        onSelect: () => tools.onChange(tool, !on),
      });
    }
  }
  return (
    <HeaderMenu
      label={t("bible.chapter.menu")}
      trigger={<DotsIcon />}
      items={items}
      triggerClassName="shrink-0"
    />
  );
});
