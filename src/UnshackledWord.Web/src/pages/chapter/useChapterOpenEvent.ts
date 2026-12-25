import { useEffect, useRef } from "react";
import { track } from "@/lib/analytics";
import type { BibleStructureBook, ChapterRef } from "@/lib/bible/types";

/** The analytics event `chapter-open`, once per chapter shown; a change of the reader view is no new chapter. */
export function useChapterOpenEvent(
  books: readonly BibleStructureBook[] | undefined,
  chapter: ChapterRef | null,
) {
  const bookId = chapter?.bookId;
  const chapterNumber = chapter?.chapter;
  const testament = books?.find((b) => b.id === bookId)?.testament;
  const tracked = useRef("");
  useEffect(() => {
    const key = `${bookId}:${chapterNumber}`;
    if (!testament || tracked.current === key) return;
    tracked.current = key;
    track("chapter-open", { testament });
  }, [bookId, chapterNumber, testament]);
}
