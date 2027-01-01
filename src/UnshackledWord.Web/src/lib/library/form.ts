import type { PickerEntry } from "@/components/CreatablePicker";
import { checkIsbn, type IsbnRow, isbnRow } from "@/lib/isbn";
import {
  type Author,
  type Book,
  LIBRARY_LIMITS,
  type Publisher,
  type SaveBookRequest,
} from "./types";

/** The book form as typed: numbers stay text until they are sent. */
export interface BookDraft {
  title: string;
  subtitle: string;
  authors: PickerEntry[];
  /** At most one; a list because the picker takes one. */
  publisher: PickerEntry[];
  firstPage: string;
  lastPage: string;
  year: string;
  edition: string;
  description: string;
  isbns: IsbnRow[];
}

/** The places an error can stand at; `form` is next to the save button. */
export type BookField =
  | "title"
  | "subtitle"
  | "authors"
  | "publisher"
  | "firstPage"
  | "lastPage"
  | "year"
  | "edition"
  | "description"
  | "isbns"
  | "form";

/** Keys under `library.errors`. */
export type BookErrors = Partial<Record<BookField, string>>;

export const authorName = ({ lastName, firstName }: Pick<Author, "lastName" | "firstName">) =>
  firstName ? `${lastName}, ${firstName}` : lastName;

export const authorEntry = (author: Author): PickerEntry => ({
  id: author.id,
  label: authorName(author),
  detail: author.note,
});

export const publisherEntry = (publisher: Publisher): PickerEntry => ({
  id: publisher.id,
  label: publisher.name,
  detail: publisher.place,
});

/** "Newton, John" and "John Newton" both give the last name Newton. */
export function splitName(text: string): { lastName: string; firstName: string } {
  const name = text.trim().replace(/\s+/g, " ");
  const comma = name.indexOf(",");
  if (comma >= 0) {
    return {
      lastName: name.slice(0, comma).trim(),
      firstName: name.slice(comma + 1).trim(),
    };
  }
  const space = name.lastIndexOf(" ");
  return { lastName: name.slice(space + 1), firstName: name.slice(0, Math.max(space, 0)) };
}

export function draftFrom(book?: Book): BookDraft {
  return {
    title: book?.title ?? "",
    subtitle: book?.subtitle ?? "",
    authors: book?.authors.map(authorEntry) ?? [],
    publisher: book?.publisher ? [publisherEntry(book.publisher)] : [],
    firstPage: String(book?.firstPage ?? 1),
    lastPage: book ? String(book.lastPage) : "",
    year: book?.year === undefined ? "" : String(book.year),
    edition: book?.edition ?? "",
    description: book?.description ?? "",
    isbns: book?.isbns.length ? book.isbns.map((value) => isbnRow(value)) : [isbnRow()],
  };
}

/** The number of a page field, null when it is none from 1 to the largest page. */
export function pageNumber(text: string): number | null {
  const value = text.trim();
  if (!/^\d{1,5}$/.test(value)) return null;
  const page = Number(value);
  return page >= 1 && page <= LIBRARY_LIMITS.maxPage ? page : null;
}

export const maxYear = () => new Date().getFullYear() + 1;

/** The checks of the form; ISBNs that are already taken are added by the form, which knows them. */
export function validate(draft: BookDraft): BookErrors {
  const errors: BookErrors = {};
  if (!draft.title.trim()) errors.title = "title";
  if (draft.authors.length === 0) errors.authors = "authors";
  const first = pageNumber(draft.firstPage);
  const last = pageNumber(draft.lastPage);
  if (first === null) errors.firstPage = "firstPage";
  if (last === null) errors.lastPage = "lastPage";
  else if (first !== null && last < first) errors.lastPage = "pageOrder";
  const year = draft.year.trim();
  if (
    year &&
    !(/^\d{4}$/.test(year) && Number(year) >= LIBRARY_LIMITS.minYear && Number(year) <= maxYear())
  )
    errors.year = "year";
  if (draft.isbns.some((row) => row.value.trim() && "error" in checkIsbn(row.value)))
    errors.isbns = "isbnCheckDigit";
  return errors;
}

/** Only for a draft without errors. */
export function toRequest(draft: BookDraft): SaveBookRequest {
  const optional = (text: string) => text.trim() || undefined;
  return {
    title: draft.title.trim(),
    subtitle: optional(draft.subtitle),
    authorIds: draft.authors.map((author) => author.id),
    publisherId: draft.publisher[0]?.id,
    firstPage: Number(draft.firstPage),
    lastPage: Number(draft.lastPage),
    year: draft.year.trim() ? Number(draft.year) : undefined,
    edition: optional(draft.edition),
    description: optional(draft.description),
    isbns: draft.isbns.map((row) => row.value.trim()).filter(Boolean),
  };
}

const CODE_FIELDS: Record<string, BookField> = {
  title: "title",
  subtitle: "subtitle",
  authors: "authors",
  duplicateAuthor: "authors",
  unknownAuthor: "authors",
  unknownPublisher: "publisher",
  pages: "lastPage",
  year: "year",
  edition: "edition",
  description: "description",
  tooManyIsbns: "isbns",
  isbnFormat: "isbns",
  isbnCheckDigit: "isbns",
};

/** The errors of a code the server refused a book with, undefined for an unknown code. */
export function serverErrors(code: string): BookErrors | undefined {
  const field = CODE_FIELDS[code];
  if (!field) return undefined;
  const key = code === "unknownPublisher" ? "publisher" : code === "pages" ? "pageOrder" : code;
  return { [field]: key };
}
