/** The page a page query of the search overlay names, in the chosen printed edition (roadmap 0040.13f). */
import { useQuery } from "@tanstack/react-query";
import type { BookPlace } from "@/components/BookView";
import { ApiError } from "@/lib/api";
import { useBookEdition } from "@/lib/bible/bookSettings";
import { bookTextQuery } from "@/lib/bible/queries";
import { useReaderLevel } from "@/lib/revision/readerLevel";
import { wordFinder } from "./editionPages";
import { usePrintColumns, usePrintLayouts } from "./queries";
import type { PrintColumns, PrintLayout } from "./types";

/** Where a printed page begins. A page counts as estimated as in the page bar: when one of its columns is. */
export function pageStart(data: PrintColumns, page: number) {
  const columns = data.columns.filter((c) => c.page === page);
  // a recorded start that contradicts its neighbours is not trusted
  const first = columns.find((c) => !c.check) ?? columns[0];
  if (!first) return undefined;
  return {
    hebRefId: first.hebRefId,
    position: first.position,
    bookId: Math.floor(first.hebRefId / 1_000_000),
    estimated: columns.some((c) => c.estimated),
  };
}

/** History state that makes the book view open exactly this printed page. */
export const printedPageState = (page: number): { bookSheet: BookPlace } => ({
  bookSheet: { page, last: false, exact: true },
});

export type PageSearch =
  | { kind: "noEdition" }
  | { kind: "loading" }
  | { kind: "error"; retry: () => void }
  | { kind: "outside"; edition: PrintLayout }
  | { kind: "unplaced"; edition: PrintLayout }
  | {
      kind: "found";
      edition: PrintLayout;
      estimated: boolean;
      bookId: number;
      chapter: number;
      verse: number;
      /** Enter opens it; an estimated page only if the edition allows that. */
      canEnter: boolean;
    };

/** `page` undefined (no page query) loads nothing. */
export function usePageSearch(page: number | undefined): PageSearch {
  const chosen = useBookEdition();
  const reader = useReaderLevel();
  const wanted = page !== undefined && chosen !== undefined;
  const list = usePrintLayouts(wanted);
  const edition = wanted
    ? list.data?.find((l) => l.id === chosen && l.state !== "rejected")
    : undefined;
  const inside =
    edition !== undefined &&
    page !== undefined &&
    page >= edition.firstPage &&
    page <= edition.lastPage;
  const columns = usePrintColumns(inside ? edition.id : undefined);
  const start = inside && columns.data ? pageStart(columns.data, page) : undefined;
  const text = useQuery({
    ...bookTextQuery(start?.bookId ?? 0, reader.level),
    enabled: start !== undefined && reader.ready,
  });

  if (!wanted) return { kind: "noEdition" };
  if (columns.error instanceof ApiError && columns.error.status === 404) {
    return { kind: "noEdition" };
  }
  const failed = [list, columns, text].filter((query) => query.isError);
  if (failed.length > 0) {
    return { kind: "error", retry: () => failed.forEach((query) => void query.refetch()) };
  }
  if (!list.data) return { kind: "loading" };
  if (!edition) return { kind: "noEdition" };
  if (!inside) return { kind: "outside", edition };
  if (!columns.data) return { kind: "loading" };
  if (!start) return { kind: "unplaced", edition };
  const words = text.data;
  const word = words?.[wordFinder(words)(start.hebRefId, start.position)];
  if (!word) return { kind: "loading" };
  return {
    kind: "found",
    edition,
    estimated: start.estimated,
    bookId: start.bookId,
    chapter: word.chapter,
    verse: word.verse,
    canEnter: !start.estimated || edition.openEstimatedPages,
  };
}
