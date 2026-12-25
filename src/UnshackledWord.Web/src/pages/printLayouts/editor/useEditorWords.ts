import { type UseQueryResult, useQueries } from "@tanstack/react-query";
import { useMemo } from "react";
import { ELB1871_ONLY_LEVEL } from "@/lib/bible/api";
import type { BookWord } from "@/lib/bible/bookLayout";
import { bookTextQuery } from "@/lib/bible/queries";
import type { BibleStructureBook } from "@/lib/bible/types";
import { wordFinder } from "@/lib/printLayouts/editionPages";
import { type PrintPageData, wordKeyOf, wordOfKey } from "@/lib/printLayouts/page";

const combine = (results: UseQueryResult<BookWord[]>[]) => ({
  texts: results.map((r) => r.data),
  isError: results.some((r) => r.isError),
  retry: () => {
    for (const r of results) if (r.isError) void r.refetch();
  },
});

const bookOf = (hebRefId: number) => Math.floor(hebRefId / 1_000_000);

/**
 * The text around a printed page, over Bible book borders: the books it lies in and one on each side (`pad` adds more).
 * Always the unrevised Elb1871, on whose words the positions are recorded.
 */
export function useEditorWords(
  data: PrintPageData,
  books: readonly BibleStructureBook[],
  pad: number,
) {
  const ids = useMemo(() => {
    const starts = [...data.columns, ...(data.nextPage ? [data.nextPage] : [])].map((s) =>
      bookOf(s.hebRefId),
    );
    const sorted = books.map((b) => b.id).sort((a, b) => a - b);
    const first = sorted.indexOf(Math.min(...starts));
    const last = sorted.indexOf(Math.max(...starts));
    return sorted.slice(Math.max(0, first - 1 - pad), last + 2 + pad);
  }, [data, books, pad]);
  const { texts, isError, retry } = useQueries({
    queries: ids.map((id) => bookTextQuery(id, ELB1871_ONLY_LEVEL)),
    combine,
  });
  const loaded = useMemo(
    () =>
      texts.length === 0 || texts.some((t) => t === undefined)
        ? undefined
        : (texts as BookWord[][]).flat(),
    [texts],
  );
  const text = useMemo(() => {
    if (!loaded) return undefined;
    const indexes = new Map(
      loaded.map((word, i) => [
        wordKeyOf({ hebRefId: word.hebRefId ?? 0, position: word.position ?? 0 }),
        i,
      ]),
    );
    const find = wordFinder(loaded);
    return {
      words: loaded,
      /** Index of a word; of the nearest one where it is not there. */
      indexOf: (key: number) => {
        const { hebRefId, position } = wordOfKey(key);
        return indexes.get(key) ?? find(hebRefId, position);
      },
    };
  }, [loaded]);
  const sortedIds = books.map((b) => b.id);
  return {
    text,
    isError,
    retry,
    moreBefore: ids.length > 0 && sortedIds.some((id) => id < (ids[0] as number)),
    moreAfter: ids.length > 0 && sortedIds.some((id) => id > (ids[ids.length - 1] as number)),
  };
}
