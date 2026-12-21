import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import type { ChapterOverview } from "@/lib/reading/api";

export interface ChapterTilesProps {
  chapters: readonly ChapterOverview[];
  selected: number;
  onSelect: (chapter: number) => void;
}

/** One tile per chapter, filled from the bottom by its read share; a full chapter also shows a check. */
export const ChapterTiles = memo(function ChapterTiles({
  chapters,
  selected,
  onSelect,
}: ChapterTilesProps) {
  const { t } = useTranslation();
  return (
    <ul className="grid grid-cols-6 gap-1 sm:grid-cols-8 md:grid-cols-10 xl:grid-cols-12">
      {chapters.map(({ chapter, read, total }) => {
        const share = total > 0 ? Math.min(100, (read / total) * 100) : 0;
        const full = total > 0 && read >= total;
        return (
          <li key={chapter}>
            <Button
              variant="inline"
              aria-pressed={chapter === selected}
              aria-label={t("reading.overview.chapterLabel", { chapter, read, total })}
              onClick={() => onSelect(chapter)}
              className={`relative flex h-11 w-full items-center justify-center gap-0.5 overflow-hidden rounded-sm border font-sans text-sm tabular-nums aria-pressed:outline-2 aria-pressed:outline-offset-1 aria-pressed:outline-accent ${
                full ? "border-read font-semibold text-read" : "border-border text-fg"
              }`}
            >
              <svg aria-hidden="true" className="absolute inset-0 size-full">
                <rect width="100%" height="100%" className="fill-surface" />
                <rect
                  y={`${100 - share}%`}
                  width="100%"
                  height={`${share}%`}
                  className={full ? "fill-read/25" : "fill-read/15"}
                />
              </svg>
              <span aria-hidden="true" className="relative">
                {chapter}
              </span>
              {full && (
                <svg
                  aria-hidden="true"
                  viewBox="0 0 24 24"
                  className="relative size-3"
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
          </li>
        );
      })}
    </ul>
  );
});
