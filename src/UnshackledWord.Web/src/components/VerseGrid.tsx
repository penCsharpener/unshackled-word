import {
  type FocusEvent,
  type KeyboardEvent,
  memo,
  useCallback,
  useSyncExternalStore,
} from "react";
import { useTranslation } from "react-i18next";
import type { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { PAINT_HANDLE, PAINT_ROW, useRangePaint } from "@/lib/reading/useRangePaint";
import { Button } from "./Button";

export interface VerseGridProps {
  store: ChapterReadingStore;
  /** verse numbers of the chapter, ascending (from the overview totals) */
  verses: readonly number[];
  /** Accessible name of the group, e.g. "Verse von Johannes 3". */
  label: string;
  /** Read-only, e.g. a finished read-through. */
  disabled?: boolean;
}

interface CellProps {
  store: ChapterReadingStore;
  verse: number;
  /** the one cell in the tab order; the others are reached with the arrow keys */
  tabStop: boolean;
  disabled: boolean;
}

const VerseCell = memo(function VerseCell({ store, verse, tabStop, disabled }: CellProps) {
  const { t } = useTranslation();
  const read = useSyncExternalStore(
    store.subscribe,
    useCallback(() => store.isRead(verse), [store, verse]),
  );
  return (
    <Button
      variant="inline"
      {...{ [PAINT_HANDLE]: verse, [PAINT_ROW]: verse }}
      aria-pressed={read}
      aria-label={t("reading.verse", { verse })}
      disabled={disabled}
      tabIndex={tabStop ? 0 : -1}
      className={`flex h-11 touch-none select-none items-center justify-center gap-0.5 rounded-sm border font-sans text-sm tabular-nums hover:bg-surface-muted disabled:cursor-not-allowed disabled:opacity-60 ${
        read ? "border-read bg-read/15 font-semibold text-read" : "border-border bg-surface text-fg"
      }`}
    >
      <span aria-hidden="true">{verse}</span>
      {read && (
        <svg
          aria-hidden="true"
          viewBox="0 0 24 24"
          className="size-3"
          fill="none"
          stroke="currentColor"
          strokeWidth="3"
          strokeLinecap="round"
          strokeLinejoin="round"
        >
          <path d="M4 12.5 9.5 18 20 6.5" />
        </svg>
      )}
    </Button>
  );
});

const cellOf = (grid: HTMLElement, verse: number) =>
  grid.querySelector<HTMLElement>(`[${PAINT_HANDLE}="${verse}"]`);

/**
 * Verse grid of one chapter (roadmap 0038.3f): one toggle per verse with the same tap, drag and Shift + click marking
 * as the reader (`useRangePaint`). It is the keyboard and screen reader equivalent of the verse ring: one tab stop,
 * arrow keys move the focus, Space or Enter toggles. A tick re-renders only its own cell.
 */
export const VerseGrid = memo(function VerseGrid({
  store,
  verses,
  label,
  disabled = false,
}: VerseGridProps) {
  const paint = useRangePaint(disabled ? undefined : store, verses);

  const move = (event: KeyboardEvent<HTMLFieldSetElement>) => {
    const current = Number((event.target as HTMLElement).getAttribute(PAINT_HANDLE));
    const index = verses.indexOf(current);
    if (index < 0 || event.altKey || event.ctrlKey || event.metaKey) return;
    // cells per row: the cells that share the first one's top edge
    const top = cellOf(event.currentTarget, verses[0] as number)?.offsetTop;
    const perRow = Math.max(
      1,
      verses.filter((v) => cellOf(event.currentTarget, v)?.offsetTop === top).length,
    );
    const target = {
      ArrowLeft: index - 1,
      ArrowRight: index + 1,
      ArrowUp: index - perRow,
      ArrowDown: index + perRow,
      Home: 0,
      End: verses.length - 1,
    }[event.key];
    if (target === undefined) return;
    // the page uses left and right for the previous and next chapter
    event.preventDefault();
    const verse = verses[Math.max(0, Math.min(verses.length - 1, target))];
    if (verse !== undefined) cellOf(event.currentTarget, verse)?.focus();
  };
  // the tab stop follows the focus without a re-render: only the attribute of two cells changes
  const follow = (event: FocusEvent<HTMLFieldSetElement>) => {
    for (const cell of event.currentTarget.querySelectorAll<HTMLElement>(`[tabindex="0"]`))
      cell.tabIndex = -1;
    (event.target as HTMLElement).tabIndex = 0;
  };

  return (
    <fieldset
      className="m-0 grid min-w-0 grid-cols-6 gap-1 border-0 p-0 sm:grid-cols-8 md:grid-cols-10 xl:grid-cols-12"
      {...paint}
      onKeyDown={move}
      onFocus={follow}
    >
      <legend className="sr-only">{label}</legend>
      {verses.map((verse, index) => (
        <VerseCell
          key={verse}
          store={store}
          verse={verse}
          tabStop={index === 0}
          disabled={disabled}
        />
      ))}
    </fieldset>
  );
});
