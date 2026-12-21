import { type ReactNode, type Ref, useLayoutEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import type { FlyoutPlacement } from "@/lib/bible/readerLayout";
import { Button } from "./Button";
import { Icon } from "./Icon";

export interface WordFlyoutProps {
  /** id for `aria-controls` of the word */
  id: string;
  /** accessible name */
  label: string;
  /** e.g. "Philipper 4,5" */
  title: string;
  /** Written to `data-flyout`; `index.css` places the fly-out by it, never in the grid of the reader. */
  placement: Exclude<FlyoutPlacement, "sheet">;
  /** "Zuletzt": words to go back to; no row while empty */
  recent: readonly { key: string; label: string }[];
  onRecent: (key: string) => void;
  onClose: () => void;
  /** Buttons between title and close button (note). */
  actions?: ReactNode;
  /** The content starts at the top again when this changes. */
  contentKey: string;
  children: ReactNode;
  ref?: Ref<HTMLDivElement>;
}

/** Shell of the word detail next to the text: head, the last words and a scrolling body. Not modal; the text stays usable. */
export function WordFlyout({
  id,
  label,
  title,
  placement,
  recent,
  onRecent,
  onClose,
  actions,
  contentKey,
  children,
  ref,
}: WordFlyoutProps) {
  const { t } = useTranslation();
  const body = useRef<HTMLDivElement>(null);
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs once per shown word
  useLayoutEffect(() => {
    if (body.current) body.current.scrollTop = 0;
  }, [contentKey]);
  return (
    <div className="word-flyout" data-flyout={placement}>
      <div
        ref={ref}
        id={id}
        role="dialog"
        aria-label={label}
        tabIndex={-1}
        className="word-flyout-card flex flex-col rounded-lg border border-border bg-surface font-sans text-fg shadow-lg"
      >
        <div className="flex items-center gap-1 pt-2 pe-3 pb-1 ps-5">
          <h2 className="me-auto min-w-0 font-scripture text-lg font-semibold">{title}</h2>
          {actions}
          <Button
            variant="ghost"
            size="sm"
            className="size-10 text-fg-muted"
            aria-label={t("bible.wordDetail.close")}
            title={t("bible.wordDetail.close")}
            onClick={onClose}
          >
            <Icon name="close" size="md" />
          </Button>
        </div>
        <div ref={body} className="min-h-0 overflow-y-auto px-5 pt-1 pb-5">
          {recent.length > 0 && (
            <div className="mb-4 flex flex-wrap items-center gap-1.5 text-sm text-fg-muted">
              <span id={`${id}-recent`}>{t("bible.wordDetail.recent")}</span>
              <ul aria-labelledby={`${id}-recent`} className="flex flex-wrap gap-1.5">
                {recent.map((word) => (
                  <li key={word.key}>
                    <Button
                      variant="chip"
                      lang="de"
                      className="font-scripture"
                      onClick={() => onRecent(word.key)}
                    >
                      {word.label}
                    </Button>
                  </li>
                ))}
              </ul>
            </div>
          )}
          {children}
        </div>
      </div>
    </div>
  );
}
