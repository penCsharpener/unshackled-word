import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";

/** One chapter of `GET api/maintainer/lxx/coverage` (book 1..39, Rahlfs chapter; counts over both Daniel text forms). */
export interface LxxCoverageChapter {
  bibleBookId: number;
  chapter: number;
  /** Units with words: the most verses a run over the chapter asks about. */
  units: number;
  words: number;
  /** Not confirmed, answered by an open AI proposal or AI-tagged (the nt-form prefill does not count). */
  aiTagged: number;
  confirmed: number;
}

export interface LxxCoverage {
  chapters: LxxCoverageChapter[];
}

export const lxxCoverageKeys = { all: ["maintainer", "lxx", "coverage"] as const };

/** Tagging coverage per chapter (Wartung tab "LXX-Tagging"); refreshed by the bulk queue whenever a run ends. */
export function useLxxCoverage(enabled = true) {
  return useQuery({
    queryKey: lxxCoverageKeys.all,
    queryFn: ({ signal }) => api.get<LxxCoverage>("/maintainer/lxx/coverage", signal),
    enabled,
    staleTime: 0,
  });
}

/** Chapters grouped by book, both sorted. */
export function chaptersByBook(
  chapters: readonly LxxCoverageChapter[],
): Map<number, LxxCoverageChapter[]> {
  const books = new Map<number, LxxCoverageChapter[]>();
  for (const chapter of [...chapters].sort(
    (a, b) => a.bibleBookId - b.bibleBookId || a.chapter - b.chapter,
  )) {
    const list = books.get(chapter.bibleBookId) ?? [];
    list.push(chapter);
    books.set(chapter.bibleBookId, list);
  }
  return books;
}
