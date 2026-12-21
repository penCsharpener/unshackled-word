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
  /** Steps to the verse before or after the one in the title; absent = no buttons. */
  step?: {
    previousLabel: string;
    nextLabel: string;
    hasPrevious: boolean;
    hasNext: boolean;
    onStep: (step: -1 | 1) => void;
  };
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
  step,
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
      <Button
        variant="ghost"
        size="sm"
        className="mx-auto flex! h-5 w-24 shrink-0 items-center justify-center p-0!"
        // A touch target only: the close button below has the same action for keyboard and screen readers
        aria-hidden="true"
        tabIndex={-1}
        data-sheet-grip=""
        title={t("bible.studySheet.grip")}
        onClick={onClose}
      >
        <span aria-hidden="true" className="h-1 w-10 rounded-full bg-border" />
      </Button>
      <div className="flex shrink-0 items-center ps-2 pe-2">
        {step && (
          <Button
            variant="ghost"
            size="sm"
            className="size-10 shrink-0 text-fg-muted"
            disabled={!step.hasPrevious}
            aria-label={step.previousLabel}
            title={step.previousLabel}
            onClick={() => step.onStep(-1)}
          >
            <Icon name="previous" size="md" />
          </Button>
        )}
        <h2
          className={`min-w-0 truncate font-scripture text-base font-semibold ${step ? "text-center" : "ps-2"}`}
        >
          {title}
        </h2>
        {step && (
          <Button
            variant="ghost"
            size="sm"
            className="size-10 shrink-0 text-fg-muted"
            disabled={!step.hasNext}
            aria-label={step.nextLabel}
            title={step.nextLabel}
            onClick={() => step.onStep(1)}
          >
            <Icon name="next" size="md" />
          </Button>
        )}
        <span className="me-auto" />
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
            fit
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
