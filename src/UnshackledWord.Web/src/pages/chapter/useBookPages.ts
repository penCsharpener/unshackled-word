import { type UseQueryResult, useQueries, useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { ApiError } from "@/lib/api";
import { useBookFont, useHebrewFont } from "@/lib/bible/bookFont";
import {
  type BookGeometry,
  type BookPageLayout,
  type BookWord,
  layoutBook,
  layoutColumns,
} from "@/lib/bible/bookLayout";
import { measureBookText, measureOriginalText } from "@/lib/bible/bookMeasure";
import { type BookText, useBookEdition, useBookGeometry } from "@/lib/bible/bookSettings";
import { hyphenateGerman } from "@/lib/bible/hyphenation";
import { DANIEL_BOOK_ID, hasLxx, lxxLabel, useLxxForm } from "@/lib/bible/lxx";
import { layoutOriginal, type OriginalLayoutInput } from "@/lib/bible/originalPages";
import { bookTextQuery, originalTextQuery } from "@/lib/bible/queries";
import type { BibleStructureBook, OriginalText } from "@/lib/bible/types";
import {
  editionWindow,
  geometryOf,
  placeColumns,
  startOfPage,
} from "@/lib/printLayouts/editionPages";
import { usePrintColumns, usePrintLayouts } from "@/lib/printLayouts/queries";

const combine = (results: UseQueryResult<BookWord[]>[]) => ({
  texts: results.map((r) => r.data),
  isError: results.some((r) => r.isError),
  retry: () => {
    for (const r of results) if (r.isError) void r.refetch();
  },
});

const combineOriginals = (results: UseQueryResult<OriginalText>[]) => ({
  originals: results.map((r) => r.data),
  failed: results.some((r) => r.isError),
  retryOriginals: () => {
    for (const r of results) if (r.isError) void r.refetch();
  },
});

const missing = (error: unknown) => error instanceof ApiError && error.status === 404;

/** The German pages and what the original ones are derived from. */
type GermanLayout = Pick<OriginalLayoutInput, "words" | "titles" | "breaks"> & {
  pages: BookPageLayout[];
};

export interface BookPagesOptions {
  /** All Bible books, by id. */
  books: readonly BibleStructureBook[];
  bookId: number;
  level: number;
  /** The literalness level is known. */
  ready: boolean;
  /**
   * What stands on the pages; the German ones are laid out in any case and shown until the others are there. `lxx`: the
   * books of the New Testament show the original text.
   */
  text?: BookText;
}

/**
 * The laid out pages of the book view: of the open Bible book in the free layout; with a printed edition (`uw.book.edition`,
 * roadmap 0040.9f) the pages that hold words of it, together with the other Bible books on those pages. With the original
 * text (roadmap 0042) `words` and the columns still count the German words.
 */
export function useBookPages({ books, bookId, level, ready, text = "de" }: BookPagesOptions) {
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

  const wantsOriginal = text !== "de";
  const [lxxForm] = useLxxForm();
  const queryOf = useCallback(
    (id: number) =>
      text === "lxx" && hasLxx(id)
        ? originalTextQuery(id, "lxx", id === DANIEL_BOOK_ID ? lxxForm : undefined)
        : originalTextQuery(id, "original"),
    [text, lxxForm],
  );
  const { originals, failed, retryOriginals } = useQueries({
    queries: (wanted && wantsOriginal ? ids : []).map(queryOf),
    combine: combineOriginals,
  });
  const hebrew = originals.some((original) => original?.language === "hebrew");
  const hebrewFont = useHebrewFont(hebrew);

  // the books next to the pages: turning over a border does not wait for them
  const client = useQueryClient();
  useEffect(() => {
    if (!window || !words) return;
    for (const id of [window.firstBook - 1, window.lastBook + 1]) {
      if (!books.some((b) => b.id === id)) continue;
      void client.prefetchQuery(bookTextQuery(id, level));
      if (wantsOriginal) void client.prefetchQuery(queryOf(id));
    }
  }, [client, window, words, books, level, wantsOriginal, queryOf]);

  const geometry = useMemo<BookGeometry>(
    () => (edition ? geometryOf(edition) : free),
    [edition, free],
  );

  const german = useMemo<GermanLayout | undefined>(() => {
    if (!words || font.status !== "ready") return undefined;
    // the printed book is German, whatever the language of the interface
    const titleOf = (id?: number) => books.find((b) => b.id === id)?.nameDe ?? "";
    if (!wantsEdition) {
      const title = titleOf(words[0]?.book);
      const pages = layoutBook({
        title,
        words,
        geometry,
        measure: measureBookText,
        hyphenate: hyphenateGerman,
      });
      return { pages, words, titles: new Map([[0, title]]) };
    }
    if (!window || !data) return undefined;
    const titles = new Map<number, string>();
    words.forEach((word, index) => {
      if (words[index - 1]?.book !== word.book) titles.set(index, titleOf(word.book));
    });
    const placed = placeColumns(window, data, geometry.linesPerColumn, words);
    const pages = layoutColumns({
      words,
      titles,
      geometry,
      measure: measureBookText,
      hyphenate: hyphenateGerman,
      ...placed,
    });
    return { pages, words, titles, breaks: placed.breaks };
  }, [words, font.status, books, wantsEdition, window, data, geometry]);

  const fontReady = !hebrew || hebrewFont.status === "ready";
  // only the references before the additions of the LXX are written in the language of the interface
  const { i18n } = useTranslation();
  const language = text === "lxx" ? i18n.language : "de";
  const original = useMemo(() => {
    if (!wantsOriginal || !german || !fontReady || originals.length === 0) return undefined;
    const texts = new Map<number, OriginalText>();
    for (const one of originals) {
      if (!one) return undefined;
      texts.set(one.bibleBookId, one);
    }
    return layoutOriginal({
      ...german,
      texts,
      geometry,
      measureOf: measureOriginalText,
      labelOf: (label, book) => lxxLabel(label, book, books, language),
    });
  }, [wantsOriginal, german, fontReady, originals, geometry, books, language]);
  const originalFailed = failed || (hebrew && hebrewFont.status === "error");

  const columnsFailed = wantsEdition && columns.isError;
  const listFailed = chosen !== undefined && list.isError;
  return {
    words,
    pages: original ?? german?.pages,
    /** What `pages` show: German also while the original text is on its way or has failed. */
    shownText: original ? text : ("de" as const),
    originalLoading: wantsOriginal && !!german && !original && !originalFailed,
    retryOriginal:
      wantsOriginal && !original && originalFailed
        ? () => {
            retryOriginals();
            if (hebrewFont.status === "error") hebrewFont.retry();
          }
        : undefined,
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
