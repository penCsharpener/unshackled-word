import type { PickerEntry } from "@/components/CreatablePicker";
import { libraryApi } from "@/lib/library/api";
import { authorEntry, authorName, publisherEntry } from "@/lib/library/form";
import type { Book, EntryKind } from "@/lib/library/types";

/** A book as it is shown in the merge: enough to tell two editions apart. */
export const bookEntry = (book: Book): PickerEntry => ({
  id: book.id,
  label: book.title,
  detail: [
    book.authors.map(authorName).join("; "),
    book.publisher?.name,
    book.year,
    `${book.firstPage}–${book.lastPage}`,
  ]
    .filter(Boolean)
    .join(" · "),
});

/** The search of the merge dialog. */
export async function searchEntries(
  kind: EntryKind,
  query: string,
  signal?: AbortSignal,
): Promise<PickerEntry[]> {
  if (kind === "books") return (await libraryApi.books(query, signal)).books.map(bookEntry);
  if (kind === "authors") return (await libraryApi.authors(query, signal)).map(authorEntry);
  return (await libraryApi.publishers(query, signal)).map(publisherEntry);
}
