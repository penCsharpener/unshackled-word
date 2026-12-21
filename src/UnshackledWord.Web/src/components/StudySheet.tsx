import type { ReactNode, Ref } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "./Button";
import { Icon } from "./Icon";
import { type TabItem, Tabs } from "./Tabs";

export type StudySheetView = "peek" | "expanded";

export interface StudySheetProps {
  /** id for `aria-controls` of what opened it */
  id: string;
  /** accessible name */
  label: string;
  /** e.g. "Philipper 4,5" */
  title: string;
  /** `peek`: a low sheet with the essentials; `expanded`: 62 % of the height with the tabs of all tools. */
  view: StudySheetView;
  onViewChange: (view: StudySheetView) => void;
  onClose: () => void;
  tabs: TabItem[];
  activeTab: string;
  onTabChange: (key: string) => void;
  /** Buttons before expand and close (note), expanded only. */
  actions?: ReactNode;
  children: ReactNode;
  ref?: Ref<HTMLDivElement>;
}

/**
 * Bottom sheet of the reader on small screens. Not modal: the text above stays readable, scrollable and tappable. Its
 * height is the token `--sheet-h`, which the floating button, the toasts and the page end keep clear of.
 */
export function StudySheet({
  id,
  label,
  title,
  view,
  onViewChange,
  onClose,
  tabs,
  activeTab,
  onTabChange,
  actions,
  children,
  ref,
}: StudySheetProps) {
  const { t } = useTranslation();
  const expanded = view === "expanded";
  const toggleLabel = t(expanded ? "bible.studySheet.collapse" : "bible.studySheet.expand");
  return (
    <div
      ref={ref}
      id={id}
      role="dialog"
      aria-label={label}
      tabIndex={-1}
      data-study-sheet=""
      data-view={view}
      className="study-sheet flex flex-col border-t border-border bg-surface font-sans text-fg shadow-lg"
    >
      <div className="flex shrink-0 items-center ps-4 pe-2">
        <h2 className="me-auto min-w-0 truncate font-scripture text-base font-semibold">{title}</h2>
        {expanded && actions}
        <Button
          variant="ghost"
          size="sm"
          className="size-11 text-fg-muted"
          aria-expanded={expanded}
          aria-label={toggleLabel}
          title={toggleLabel}
          onClick={() => onViewChange(expanded ? "peek" : "expanded")}
        >
          <Icon name={expanded ? "down" : "up"} size="md" />
        </Button>
        <Button
          variant="ghost"
          size="sm"
          className="size-11 text-fg-muted"
          aria-label={t("bible.wordDetail.close")}
          title={t("bible.wordDetail.close")}
          onClick={onClose}
        >
          <Icon name="close" size="md" />
        </Button>
      </div>
      <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain px-4 pb-2">
        {expanded ? (
          <Tabs
            label={t("bible.studySheet.tabs")}
            tabs={tabs}
            active={activeTab}
            onChange={onTabChange}
            idPrefix={id}
          >
            {children}
          </Tabs>
        ) : (
          children
        )}
      </div>
    </div>
  );
}
