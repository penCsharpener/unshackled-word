import { memo, useCallback, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import type { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { PAINT_HANDLE, PAINT_ROW } from "@/lib/reading/useRangePaint";

export interface ReadUpToButtonProps {
  store: ChapterReadingStore;
  verse: number;
}

/**
 * "Bis hier gelesen" at the end of a verse (roadmap 0038.2f): marks the unread run that ends here, earlier gaps stay.
 * Hover and focus preview the run. On a read verse it is hidden but keeps its space, so the text never moves.
 */
export const ReadUpToButton = memo(function ReadUpToButton({ store, verse }: ReadUpToButtonProps) {
  const { t } = useTranslation();
  const read = useSyncExternalStore(
    store.subscribe,
    useCallback(() => store.isRead(verse), [store, verse]),
  );
  const label = t("reading.upTo", { verse });
  const show = () => store.highlight(store.runTo(verse));
  const hide = () => store.highlight([]);
  return (
    <Button
      variant="ghost"
      size="sm"
      className={`map-trigger ${read ? "invisible" : ""}`}
      aria-label={label}
      title={label}
      onMouseEnter={show}
      onMouseLeave={hide}
      onFocus={show}
      onBlur={hide}
      onClick={(event) => {
        hide();
        // the button disappears: keyboard focus goes on to the number of the same verse
        if (event.detail === 0) {
          event.currentTarget
            .closest(`[${PAINT_ROW}]`)
            ?.querySelector<HTMLElement>(`[${PAINT_HANDLE}]`)
            ?.focus();
        }
        store.mark(store.runTo(verse), true);
      }}
    >
      <svg
        aria-hidden="true"
        viewBox="0 0 24 24"
        className="size-5"
        fill="none"
        stroke="currentColor"
        strokeWidth="2"
        strokeLinecap="round"
        strokeLinejoin="round"
      >
        <path d="M12 3v11M7.5 10l4.5 4.5 4.5-4.5M4 20h16" />
      </svg>
    </Button>
  );
});
