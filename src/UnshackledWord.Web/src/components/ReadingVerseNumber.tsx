import { memo, useCallback, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import type { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { PAINT_HANDLE } from "@/lib/reading/useRangePaint";
import { Button } from "./Button";

export interface ReadingVerseNumberProps {
  store: ChapterReadingStore;
  verse: number;
}

/**
 * Number column of one verse (roadmap 0038): the verse number as a toggle, the line of read verses, the
 * line above the resume point and the preview of a range. Sits absolutely in the
 * start padding of the verse paragraph, so ticking never moves the text. Re-renders only when its own verse changes.
 * Pointer and keyboard are handled by `useRangePaint` on the surrounding article.
 */
export const ReadingVerseNumber = memo(function ReadingVerseNumber({
  store,
  verse,
}: ReadingVerseNumberProps) {
  const { t } = useTranslation();
  const read = useSyncExternalStore(
    store.subscribe,
    useCallback(() => store.isRead(verse), [store, verse]),
  );
  const highlighted = useSyncExternalStore(
    store.subscribe,
    useCallback(() => store.isHighlighted(verse), [store, verse]),
  );
  // the line above the first verse of a chapter would say nothing
  const resumeHere = useSyncExternalStore(
    store.subscribe,
    useCallback(() => verse > 1 && store.resumePoint() === verse, [store, verse]),
  );
  return (
    <>
      {highlighted && (
        <span
          aria-hidden="true"
          data-reading-preview
          className="pointer-events-none absolute inset-0 rounded-sm bg-read/15"
        />
      )}
      {resumeHere && (
        <span
          aria-hidden="true"
          data-reading-resume
          className="pointer-events-none absolute inset-x-0 -top-1 h-0.5 bg-read"
        />
      )}
      {read && (
        <span
          aria-hidden="true"
          data-reading-line
          className="pointer-events-none absolute top-0 -bottom-2 left-0 w-0.5 bg-read"
        />
      )}
      <Button
        variant="inline"
        {...{ [PAINT_HANDLE]: verse }}
        aria-pressed={read}
        aria-label={t("reading.verse", { verse })}
        className={`absolute top-0 left-0.5 flex h-10 w-9 touch-none select-none flex-col items-center gap-0.5 pt-2 font-sans text-sm leading-none tabular-nums hover:bg-surface-muted ${read ? "font-semibold text-read" : "text-fg-muted"}`}
      >
        <span aria-hidden="true">{verse}</span>
        {read && (
          <svg
            aria-hidden="true"
            viewBox="0 0 24 24"
            className="size-3.5"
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
    </>
  );
});
