// Mirrors `Domain.WebApi/Books/LibraryContracts.cs` (roadmap 0047); nulls are omitted.

import type { ReadingState } from "@/lib/readings/types";

export const LIBRARY_LIMITS = {
  titleLength: 200,
  editionLength: 40,
  descriptionLength: 1000,
  maxPage: 10_000,
  minYear: 1400,
  authors: 20,
  isbns: 10,
  personNameLength: 100,
  noteLength: 60,
  publisherNameLength: 120,
  placeLength: 80,
} as const;

export interface Author {
  id: number;
  lastName: string;
  firstName?: string;
  note?: string;
}

export interface Publisher {
  id: number;
  name: string;
  place?: string;
}

/** An entry of the author or publisher search. */
export type Counted<T> = T & { bookCount: number; canEdit: boolean };

export interface Book {
  id: number;
  title: string;
  subtitle?: string;
  authors: Author[];
  publisher?: Publisher;
  firstPage: number;
  lastPage: number;
  year?: number;
  edition?: string;
  description?: string;
  isbns: string[];
  canEdit: boolean;
  /** The caller's reading of the book (the open one, else the one closed last); only `books/{id}` sends it. */
  reading?: { id: number; state: ReadingState };
}

export interface BookList {
  books: Book[];
  total: number;
  page: number;
  pageSize: number;
}

export interface SaveBookRequest {
  title: string;
  subtitle?: string;
  authorIds: number[];
  publisherId?: number;
  firstPage: number;
  lastPage: number;
  year?: number;
  edition?: string;
  description?: string;
  isbns?: string[];
}

export type SaveAuthorRequest = Omit<Author, "id">;
export type SavePublisherRequest = Omit<Publisher, "id">;

export type EntryKind = "authors" | "publishers" | "books";
export type NameKind = Exclude<EntryKind, "books">;

/** The maintainer lists of all authors and publishers, 50 per page. */
export interface AuthorPage {
  authors: Counted<Author>[];
  total: number;
  page: number;
  pageSize: number;
}

export interface PublisherPage {
  publishers: Counted<Publisher>[];
  total: number;
  page: number;
  pageSize: number;
}

/** What a merge would move; `code` is set when it would be refused. */
export interface MergePreview {
  /** Authors and publishers. */
  books?: number;
  /** Books. */
  readings?: number;
  isbns?: number;
  /** Books: notes of all users. */
  notes?: number;
  code?: string;
}

/** Why a library request is refused. */
export interface LibraryProblem {
  code: string;
  /** `isbnInUse`: the ISBN as 13 digits. */
  isbn?: string;
  /** `isbnInUse`: the book that holds the ISBN. */
  book?: { id: number; title: string };
  /** `authorExists`, `publisherExists`: the entry with this name. */
  existingId?: number;
}
