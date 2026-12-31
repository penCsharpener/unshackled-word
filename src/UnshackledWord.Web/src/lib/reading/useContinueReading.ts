import { useState } from "react";
import { useNavigate } from "react-router";
import { chapterPath } from "@/lib/bible/books";
import { readingApi } from "./api";
import type { usePassOverview } from "./queries";
import { firstUnreadVerse, resumeChapter } from "./resume";

/**
 * "Weiterlesen" of a read-through: the chapter it opens and the action that opens it at its first unread verse. `passId` is
 * undefined for a read-through that is not active: the reader would show and mark the active one instead.
 */
export function useContinueReading(
  passId: number | undefined,
  overviewQuery: ReturnType<typeof usePassOverview>,
) {
  const navigate = useNavigate();
  const [failed, setFailed] = useState(false);
  const [opening, setOpening] = useState(false);
  const overview = overviewQuery.data;
  const target = overview && passId !== undefined ? resumeChapter(overview) : undefined;

  const continueReading = async () => {
    if (!target || passId === undefined) return;
    setFailed(false);
    setOpening(true);
    try {
      // right after a tick, or with a cached overview, the shown target is old
      const latest = overviewQuery.isFetching
        ? (await overviewQuery.refetch({ cancelRefetch: false, throwOnError: true })).data
        : overview;
      const next = latest && resumeChapter(latest);
      if (!next) return;
      const data = next.partial ? await readingApi.chapter(next, undefined, passId) : undefined;
      const verse = data ? firstUnreadVerse(next.verses, data.verses) : undefined;
      navigate(`${chapterPath(next)}${verse && verse !== next.verses[0] ? `#v${verse}` : ""}`);
    } catch {
      setFailed(true);
    } finally {
      setOpening(false);
    }
  };

  return { target, opening, failed, continueReading };
}
