import { type UseQueryResult, useQueries } from "@tanstack/react-query";
import { useMemo } from "react";
import { checkIsbn, type IsbnRow } from "@/lib/isbn";
import { libraryApi, libraryKeys } from "@/lib/library/api";
import type { Book } from "@/lib/library/types";

const isbn13Of = (value: string) => {
  const check = checkIsbn(value);
  return "isbn13" in check ? check.isbn13 : null;
};

const found = (results: UseQueryResult<Book | null>[]) => results.map((result) => result.data);

/** The books of the library that already have one of the typed ISBNs, by row; `ownId` is the book being edited. */
export function useKnownIsbns(rows: readonly IsbnRow[], ownId?: number): Map<number, Book> {
  const isbns = [...new Set(rows.flatMap((row) => isbn13Of(row.value) ?? []))];
  const books = useQueries({
    queries: isbns.map((isbn) => ({
      queryKey: libraryKeys.isbn(isbn),
      queryFn: ({ signal }: { signal: AbortSignal }) => libraryApi.bookByIsbn(isbn, signal),
    })),
    combine: found,
  });
  // `rows` and `books` keep their identity while other fields are typed into
  return useMemo(() => {
    const known = new Map<number, Book>();
    for (const row of rows) {
      const isbn = isbn13Of(row.value);
      const book = isbn && books.find((other) => other?.isbns.includes(isbn));
      if (book && book.id !== ownId) known.set(row.key, book);
    }
    return known;
  }, [rows, books, ownId]);
}
