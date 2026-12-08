import type { LxxCoverageChapter } from "./coverage";

/** At most this many verses (units) per run (`AgentRunService.MaxVerses`). */
export const MAX_UNITS_PER_RUN = 3000;

/** One run of the bulk queue: whole Rahlfs chapters `fromChapter..toChapter` of one book. */
export interface LxxBulkBlock {
  book: number;
  fromChapter: number;
  toChapter: number;
  /** Units of the block (upper bound of the verses the run asks about). */
  units: number;
}

/** Selection key of a chapter (the same string as `heatKey(String(book), String(chapter))`). */
export const chapterKey = (book: number, chapter: number): string => `${book}\u0000${chapter}`;

/**
 * Splits the selected chapters into runs: per book, chapters that follow each other in the book's chapter list (no unselected
 * chapter between them) form one block, cut again where the next chapter would take the block past `maxUnits`. A run covers one
 * book range, so blocks never cross books. Unknown keys are ignored; the order is book, then chapter.
 */
export function splitIntoBlocks(
  chapters: readonly LxxCoverageChapter[],
  selected: ReadonlySet<string>,
  maxUnits = MAX_UNITS_PER_RUN,
): LxxBulkBlock[] {
  const sorted = [...chapters].sort(
    (a, b) => a.bibleBookId - b.bibleBookId || a.chapter - b.chapter,
  );
  const blocks: LxxBulkBlock[] = [];
  let open: LxxBulkBlock | undefined;
  for (const chapter of sorted) {
    if (!selected.has(chapterKey(chapter.bibleBookId, chapter.chapter))) {
      open = undefined;
      continue;
    }
    const fits =
      open !== undefined &&
      open.book === chapter.bibleBookId &&
      open.units + chapter.units <= maxUnits;
    if (open && fits) {
      open.toChapter = chapter.chapter;
      open.units += chapter.units;
    } else {
      open = {
        book: chapter.bibleBookId,
        fromChapter: chapter.chapter,
        toChapter: chapter.chapter,
        units: chapter.units,
      };
      blocks.push(open);
    }
  }
  return blocks;
}
