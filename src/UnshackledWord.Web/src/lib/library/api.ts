import { ApiError, api } from "@/lib/api";
import type {
  Author,
  AuthorPage,
  Book,
  BookList,
  Counted,
  EntryKind,
  LibraryProblem,
  MergePreview,
  NameKind,
  Publisher,
  PublisherPage,
  SaveAuthorRequest,
  SaveBookRequest,
  SavePublisherRequest,
} from "./types";

const BASE = "/library";

/** React Query keys; `books` is everything that changes with a saved book. The answers depend on who is signed in. */
export const libraryKeys = {
  /** Everything of the library. */
  all: ["library"] as const,
  /** The maintainer lists of authors and publishers. */
  names: (kind: NameKind, query: string, page: number) =>
    ["library", "names", kind, query, page] as const,
  /** Outside `all`: refreshing the library after a merge must not ask for the deleted entry again. */
  mergePreview: (kind: EntryKind, id: number, intoId: number) =>
    ["merge-preview", kind, id, intoId] as const,
  books: ["library", "books"] as const,
  /** `userId`: `canEdit` depends on who is signed in. Without it the key is the prefix of every account's entry. */
  book: (id: number, userId?: number) =>
    userId === undefined
      ? (["library", "books", id] as const)
      : (["library", "books", id, userId] as const),
  list: (query: string, page: number, userId?: number) =>
    ["library", "books", "list", query, page, userId] as const,
  isbn: (isbn13: string) => ["library", "books", "isbn", isbn13] as const,
  search: (query: string) => ["library", "books", "search", query] as const,
};

const withQuery = (path: string, query: string) =>
  `${BASE}/${path}?query=${encodeURIComponent(query)}`;

/** Null instead of a 404. */
async function found<T>(request: Promise<T>): Promise<T | null> {
  try {
    return await request;
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  }
}

export const libraryApi = {
  /** 50 per page, ordered by title; `page` starts at 1. */
  books: (query: string, signal?: AbortSignal, page = 1) =>
    api.get<BookList>(`${withQuery("books", query)}${page > 1 ? `&page=${page}` : ""}`, signal),
  /** The book, null when there is none. */
  book: (id: number, signal?: AbortSignal) => found(api.get<Book>(`${BASE}/books/${id}`, signal)),
  /** The book with this ISBN, null when there is none. */
  bookByIsbn: (isbn13: string, signal?: AbortSignal) =>
    found(api.get<Book>(`${BASE}/books/by-isbn/${isbn13}`, signal)),
  deleteBook: (id: number) => api.delete<void>(`${BASE}/books/${id}`),
  createBook: (body: SaveBookRequest) => api.post<Book>(`${BASE}/books`, body),
  updateBook: (id: number, body: SaveBookRequest) =>
    api.put<Book>(`${BASE}/books/${id}`, { id, ...body }),
  authors: async (query: string, signal?: AbortSignal) =>
    (await api.get<{ authors: Counted<Author>[] }>(withQuery("authors", query), signal)).authors,
  createAuthor: (body: SaveAuthorRequest) => api.post<Author>(`${BASE}/authors`, body),
  publishers: async (query: string, signal?: AbortSignal) =>
    (await api.get<{ publishers: Counted<Publisher>[] }>(withQuery("publishers", query), signal))
      .publishers,
  createPublisher: (body: SavePublisherRequest) => api.post<Publisher>(`${BASE}/publishers`, body),
  /** Maintainers: all authors, 50 per page; `page` starts at 1. */
  allAuthors: (query: string, page: number, signal?: AbortSignal) =>
    api.get<AuthorPage>(`${withQuery("authors/all", query)}&page=${page}`, signal),
  allPublishers: (query: string, page: number, signal?: AbortSignal) =>
    api.get<PublisherPage>(`${withQuery("publishers/all", query)}&page=${page}`, signal),
  updateAuthor: (id: number, body: SaveAuthorRequest) =>
    api.put<Author>(`${BASE}/authors/${id}`, { id, ...body }),
  updatePublisher: (id: number, body: SavePublisherRequest) =>
    api.put<Publisher>(`${BASE}/publishers/${id}`, { id, ...body }),
  deleteName: (kind: NameKind, id: number) => api.delete<void>(`${BASE}/${kind}/${id}`),
  mergePreview: (kind: EntryKind, id: number, intoId: number, signal?: AbortSignal) =>
    api.get<MergePreview>(`${BASE}/${kind}/${id}/merge-preview?intoId=${intoId}`, signal),
  /** `id` is deleted, `intoId` remains and is returned. */
  merge: (kind: EntryKind, id: number, intoId: number) =>
    api.post<unknown>(`${BASE}/${kind}/${id}/merge`, { intoId }),
};

/** The `LibraryProblem` of a refused call, else undefined. */
export function libraryProblem(error: unknown): LibraryProblem | undefined {
  if (!(error instanceof ApiError) || !error.body) return undefined;
  try {
    const body = JSON.parse(error.body) as Partial<LibraryProblem>;
    return typeof body.code === "string" ? (body as LibraryProblem) : undefined;
  } catch {
    return undefined;
  }
}
