import { ApiError, api } from "@/lib/api";
import type {
  Author,
  Book,
  BookList,
  Counted,
  LibraryProblem,
  Publisher,
  SaveAuthorRequest,
  SaveBookRequest,
  SavePublisherRequest,
} from "./types";

const BASE = "/library";

/** React Query keys; `books` is everything that changes with a saved book. The answers depend on who is signed in. */
export const libraryKeys = {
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
