import { memo } from "react";
import { useTranslation } from "react-i18next";
import { HeaderMenu, type HeaderMenuItem } from "@/components/HeaderMenu";

export interface ChapterMenuProps {
  onNote: () => void;
  /** Reading progress on or off; absent for anonymous readers. */
  tracking?: { value: boolean; onChange: (value: boolean) => void };
  /** "KI neu" for the whole chapter; absent unless the user may revise. */
  onAiRedo?: () => void;
  /** Revision of the active verse; the book view, whose verses have no actions of their own. */
  onRevise?: () => void;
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
 * The "⋯" menu beside the chapter heading: note on the chapter, reading progress (signed in) and "KI neu"
 * (maintainer). Memoised: the page re-renders on every word hover, the props stay the same.
 */
export const ChapterMenu = memo(function ChapterMenu({
  onNote,
  tracking,
  onAiRedo,
  onRevise,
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
  if (onRevise) {
    items.push({ key: "revise", label: t("bible.book.reviseActive"), onSelect: onRevise });
  }
  if (onAiRedo) items.push({ key: "ai", label: t("agent.chapter.aiRedo"), onSelect: onAiRedo });
  return (
    <HeaderMenu
      label={t("bible.chapter.menu")}
      trigger={<DotsIcon />}
      items={items}
      triggerClassName="shrink-0"
    />
  );
});
