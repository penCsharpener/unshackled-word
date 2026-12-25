import { type UseQueryResult, useQueries, useQueryClient } from "@tanstack/react-query";
import { useEffect, useMemo } from "react";
import { ApiError } from "@/lib/api";
import { useBookFont } from "@/lib/bible/bookFont";
import {
  type BookGeometry,
  type BookPageLayout,
  type BookWord,
  layoutBook,
  layoutColumns,
} from "@/lib/bible/bookLayout";
import { measureBookText } from "@/lib/bible/bookMeasure";
import { useBookEdition, useBookGeometry } from "@/lib/bible/bookSettings";
import { bookTextQuery } from "@/lib/bible/queries";
import type { BibleStructureBook } from "@/lib/bible/types";
import { editionWindow, placeColumns, startOfPage } from "@/lib/printLayouts/editionPages";
import { usePrintColumns, usePrintLayouts } from "@/lib/printLayouts/queries";

const combine = (results: UseQueryResult<BookWord[]>[]) => ({
  texts: results.map((r) => r.data),
  isError: results.some((r) => r.isError),
  retry: () => {
    for (const r of results) if (r.isError) void r.refetch();
  },
});

const missing = (error: unknown) => error instanceof ApiError && error.status === 404;

export interface BookPagesOptions {
  /** All Bible books, by id. */
  books: readonly BibleStructureBook[];
  bookId: number;
  level: number;
  /** The literalness level is known. */
  ready: boolean;
}

/**
 * The laid out pages of the book view: of the open Bible book in the free layout; with a printed edition (`uw.book.edition`,
 * roadmap 0040.9f) the pages that hold words of it, together with the other Bible books on those pages.
 */
export function useBookPages({ books, bookId, level, ready }: BookPagesOptions) {
  const font = useBookFont();
  const chosen = useBookEdition();
  const free = useBookGeometry();
  const list = usePrintLayouts(chosen !== undefined);
  const found = list.data?.find((l) => l.id === chosen && l.state !== "rejected");
  const columns = usePrintColumns(found?.id);
  /** The chosen edition was deleted or may no longer be seen: the free layout applies. */
  const gone =
    chosen !== undefined && ((list.data !== undefined && !found) || missing(columns.error));
  const edition = chosen !== undefined && !gone ? found : undefined;
  const wantsEdition = chosen !== undefined && !gone;
  const data = edition ? columns.data : undefined;

  const window = useMemo(
    () =>
      edition && data
        ? editionWindow(edition, data, bookId, books[books.length - 1]?.id ?? bookId)
        : undefined,
    [edition, data, bookId, books],
  );
  const firstBook = window?.firstBook ?? bookId;
  const lastBook = window?.lastBook ?? bookId;
  const ids = useMemo(
    () => books.filter((b) => b.id >= firstBook && b.id <= lastBook).map((b) => b.id),
    [books, firstBook, lastBook],
  );
  const wanted = ready && (!wantsEdition || window !== undefined);
  const { texts, isError, retry } = useQueries({
    queries: (wanted ? ids : []).map((id) => bookTextQuery(id, level)),
    combine,
  });
  const words = useMemo(() => {
    if (texts.length === 0 || texts.some((t) => t === undefined)) return undefined;
    return texts.length === 1 ? texts[0] : (texts as BookWord[][]).flat();
  }, [texts]);

  // the books next to the pages: turning over a border does not wait for them
  const client = useQueryClient();
  useEffect(() => {
    if (!window || !words) return;
    for (const id of [window.firstBook - 1, window.lastBook + 1]) {
      if (books.some((b) => b.id === id)) void client.prefetchQuery(bookTextQuery(id, level));
    }
  }, [client, window, words, books, level]);

  const geometry = useMemo<BookGeometry>(
    () =>
      edition
        ? {
            columns: edition.columnsPerPage === 1 ? 1 : 2,
            linesPerColumn: edition.linesPerColumn,
            columnWidth: edition.columnWidthEm,
            versePerLine: edition.versePerLine,
          }
        : free,
    [edition, free],
  );

  const pages = useMemo<BookPageLayout[] | undefined>(() => {
    if (!words || font.status !== "ready") return undefined;
    // the printed book is German, whatever the language of the interface
    const titleOf = (id?: number) => books.find((b) => b.id === id)?.nameDe ?? "";
    if (!wantsEdition) {
      return layoutBook({
        title: titleOf(words[0]?.book),
        words,
        geometry,
        measure: measureBookText,
      });
    }
    if (!window || !data) return undefined;
    const titles = new Map<number, string>();
    words.forEach((word, index) => {
      if (words[index - 1]?.book !== word.book) titles.set(index, titleOf(word.book));
    });
    return layoutColumns({
      words,
      titles,
      geometry,
      measure: measureBookText,
      ...placeColumns(window, data, geometry.linesPerColumn, words),
    });
  }, [words, font.status, books, wantsEdition, window, data, geometry]);

  const columnsFailed = wantsEdition && columns.isError;
  const listFailed = chosen !== undefined && list.isError;
  return {
    words,
    pages,
    geometry,
    /** The chosen edition while it applies. */
    edition,
    gone,
    /** An edition is chosen and its answers are on their way or there. */
    printed: wantsEdition,
    fontError: font.status === "error" ? font.retry : undefined,
    retry:
      isError || columnsFailed || listFailed
        ? () => {
            retry();
            if (columnsFailed) void columns.refetch();
            if (listFailed) void list.refetch();
          }
        : undefined,
    hasPrevious: window?.hasPrevious,
    hasNext: window?.hasNext,
    /** The page before or after the laid out ones, to turn to. */
    pageBeside: (step: -1 | 1) => {
      const edge = step > 0 ? window?.pages[window.pages.length - 1] : window?.pages[0];
      if (!edge || !data) return undefined;
      const page = edge.number + step;
      const start = startOfPage(data, page, step < 0);
      return start && { page, ...start };
    },
  };
}
