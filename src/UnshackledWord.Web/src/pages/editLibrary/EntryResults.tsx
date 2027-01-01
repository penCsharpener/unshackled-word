import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { memo, useEffect } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Pagination, pageCountOf } from "@/components/Pagination";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { libraryApi, libraryKeys } from "@/lib/library/api";
import type { Author, Book, Counted, EntryKind, Publisher } from "@/lib/library/types";
import { parsePage } from "../books/LibraryTab";
import { BookEntryRow } from "./BookEntryRow";
import { NameRow } from "./NameRow";

type Found =
  | { kind: "authors"; entries: Counted<Author>[] }
  | { kind: "publishers"; entries: Counted<Publisher>[] }
  | { kind: "books"; entries: Book[] };

async function load(kind: EntryKind, query: string, page: number, signal: AbortSignal) {
  if (kind === "authors") {
    const { authors, total, pageSize } = await libraryApi.allAuthors(query, page, signal);
    return { kind, entries: authors, total, pageSize, query };
  }
  if (kind === "publishers") {
    const { publishers, total, pageSize } = await libraryApi.allPublishers(query, page, signal);
    return { kind, entries: publishers, total, pageSize, query };
  }
  const { books, total, pageSize } = await libraryApi.books(query, signal, page);
  return { kind, entries: books, total, pageSize, query };
}

/** The list of one tab. Holds no state of the search field or the dialogs, so neither renders it again. */
export function EntryResults({ kind }: { kind: EntryKind }) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const [params, setParams] = useSearchParams();
  const query = params.get("q") ?? "";
  const page = parsePage(params.get("page"));
  const list = useQuery({
    queryKey:
      kind === "books"
        ? // its own entry: the library tab caches the same search in another shape
          [...libraryKeys.list(query, page, user?.userId), "manage"]
        : libraryKeys.names(kind, query, page),
    queryFn: ({ signal }) => load(kind, query, page, signal),
    placeholderData: keepPreviousData,
  });
  const data = list.data;
  const pageCount = data ? pageCountOf(data.total, data.pageSize) : 1;
  /** A page behind the last one, e.g. after a deletion or merge. */
  const beyond = !list.isPlaceholderData && !!data && data.total > 0 && data.entries.length === 0;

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
        <Button onClick={() => void list.refetch()}>{t("library.retry")}</Button>
      </div>
    );
  }
  if (!data) return <p className="text-fg-muted">{t("library.loading")}</p>;
  if (data.total === 0) {
    return (
      <EmptyState>
        <p>{t(data.query ? "library.manage.noHit" : "library.manage.empty")}</p>
      </EmptyState>
    );
  }
  return (
    <>
      <EntryList {...(data as Found)} />
      <Pagination page={page} pageCount={pageCount} onPageChange={goTo} />
    </>
  );
}

const EntryList = memo(function EntryList(found: Found) {
  return (
    <ul className="flex flex-col gap-2">
      {found.kind === "books"
        ? found.entries.map((book) => <BookEntryRow key={book.id} book={book} />)
        : found.entries.map((entry) => <NameRow key={entry.id} kind={found.kind} entry={entry} />)}
    </ul>
  );
});
