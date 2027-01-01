import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { memo, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useSearchParams } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Pagination, pageCountOf } from "@/components/Pagination";
import { TextField } from "@/components/TextField";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { libraryApi, libraryKeys } from "@/lib/library/api";
import { authorName } from "@/lib/library/form";
import type { Book } from "@/lib/library/types";
import { useDebouncedValue } from "@/lib/useDebouncedValue";

const MAX_PAGE = 1_000_000;

export function parsePage(value: string | null): number {
  const page = Number(value);
  return Number.isInteger(page) && page > 0 && page <= MAX_PAGE ? page : 1;
}

/** Search and list of the library; `?q=` and `?page=` hold the state. Holds none itself, so typing stays in the field. */
export function LibraryTab() {
  const { t } = useTranslation();
  return (
    <div className="flex flex-col gap-4">
      <LibrarySearch label={t("library.search")} placeholder={t("library.searchPlaceholder")} />
      <LibraryResults />
    </div>
  );
}

/** Writes the search text to the URL once it rests, and takes it over when the URL changes (back, menu link). */
export function LibrarySearch({ label, placeholder }: { label: string; placeholder: string }) {
  const [params, setParams] = useSearchParams();
  const query = params.get("q") ?? "";
  const [text, setText] = useState(query);
  const written = useRef(query);
  const debounced = useDebouncedValue(text, 300);

  useEffect(() => {
    if (query === written.current) return;
    written.current = query;
    setText(query);
  }, [query]);

  // Only a changed search text writes to the URL (and starts again at page 1); the URL changing must not write back.
  // biome-ignore lint/correctness/useExhaustiveDependencies: keyed on the debounced search text on purpose
  useEffect(() => {
    const term = debounced.trim();
    if (term === written.current) return;
    written.current = term;
    setParams(
      (previous) => {
        const next = new URLSearchParams(previous);
        if (term) next.set("q", term);
        else next.delete("q");
        next.delete("page");
        return next;
      },
      { replace: true },
    );
  }, [debounced]);

  return (
    <TextField
      type="search"
      required={false}
      label={label}
      placeholder={placeholder}
      value={text}
      onChange={setText}
    />
  );
}

function LibraryResults() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const [params, setParams] = useSearchParams();
  const query = params.get("q") ?? "";
  const page = parsePage(params.get("page"));
  const list = useQuery({
    queryKey: libraryKeys.list(query, page, user?.userId),
    // the query travels with its answer: the empty state must fit the answer shown, not the one still loading
    queryFn: async ({ signal }) => ({
      ...(await libraryApi.books(query, signal, page)),
      query,
    }),
    placeholderData: keepPreviousData,
  });
  const data = list.data;
  const pageCount = data ? pageCountOf(data.total, data.pageSize) : 1;
  /** A page behind the last one, e.g. after a deletion. */
  const beyond = !list.isPlaceholderData && !!data && data.total > 0 && data.books.length === 0;

  function goTo(next: number, replace = false) {
    setParams(
      (previous) => {
        const changed = new URLSearchParams(previous);
        if (next > 1) changed.set("page", String(next));
        else changed.delete("page");
        return changed;
      },
      { replace },
    );
  }

  // biome-ignore lint/correctness/useExhaustiveDependencies: only when the answer shows a page behind the last one
  useEffect(() => {
    if (beyond && page > pageCount) goTo(pageCount, true);
  }, [beyond, page, pageCount]);

  if (list.isError) {
    return (
      <div className="flex flex-col items-start gap-2">
        <FormError message={describeApiError(list.error, t("library.listFailed"))} />
        <Button className="pointer-coarse:min-h-11" onClick={() => void list.refetch()}>
          {t("library.retry")}
        </Button>
      </div>
    );
  }
  if (!data) return <p className="text-fg-muted">{t("library.loading")}</p>;
  if (data.total === 0) {
    return (
      <EmptyState title={data.query ? undefined : t("library.emptyTitle")}>
        <div className="flex flex-col items-start gap-3">
          <p>{t(data.query ? "library.noHit" : "library.empty")}</p>
          <Link to="/books/new" className={`${buttonClasses()} pointer-coarse:min-h-11`}>
            {t("library.add")}
          </Link>
        </div>
      </EmptyState>
    );
  }
  return (
    <>
      <BookList books={data.books} />
      <Pagination page={page} pageCount={pageCount} onPageChange={goTo} />
    </>
  );
}

const BookList = memo(function BookList({ books }: { books: Book[] }) {
  return (
    <ul className="flex flex-col gap-2">
      {books.map((book) => (
        <BookRow key={book.id} book={book} />
      ))}
    </ul>
  );
});

const BookRow = memo(function BookRow({ book }: { book: Book }) {
  const { t } = useTranslation();
  const facts = [
    book.publisher?.name,
    book.year,
    t("library.pages", { count: book.lastPage - book.firstPage + 1 }),
  ].filter(Boolean);
  return (
    <li>
      <Link
        to={`/books/${book.id}`}
        className="flex flex-wrap justify-between gap-2 rounded-lg border border-border bg-surface p-3 hover:bg-surface-muted"
      >
        <span className="flex min-w-0 flex-col">
          <span className="font-semibold">{book.title}</span>
          <span className="text-sm text-fg-muted">{book.authors.map(authorName).join("; ")}</span>
        </span>
        <span className="text-sm text-fg-muted">{facts.join(" · ")}</span>
      </Link>
    </li>
  );
});
