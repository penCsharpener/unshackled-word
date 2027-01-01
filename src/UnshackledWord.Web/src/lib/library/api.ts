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
  book: (id: number) => ["library", "books", id] as const,
  isbn: (isbn13: string) => ["library", "books", "isbn", isbn13] as const,
  search: (query: string) => ["library", "books", "search", query] as const,
};

const withQuery = (path: string, query: string) =>
  `${BASE}/${path}?query=${encodeURIComponent(query)}`;

export const libraryApi = {
  books: (query: string, signal?: AbortSignal) =>
    api.get<BookList>(withQuery("books", query), signal),
  /** The book with this ISBN, null when there is none. */
  bookByIsbn: async (isbn13: string, signal?: AbortSignal): Promise<Book | null> => {
    try {
      return await api.get<Book>(`${BASE}/books/by-isbn/${isbn13}`, signal);
    } catch (error) {
      if (error instanceof ApiError && error.status === 404) return null;
      throw error;
    }
  },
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
