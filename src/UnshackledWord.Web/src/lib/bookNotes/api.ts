import type { QueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Author } from "@/lib/library/types";

/** An own note on a book (roadmap 0047.13). */
export interface BookNote {
  id: string;
  bookId: number;
  fromPage?: number;
  toPage?: number;
  line?: number;
  /** As written, for editing. */
  bodyMarkdown: string;
  /** With scripture references as links to the reader, for showing. */
  bodyLinked: string;
  createdAt: string;
  /** Has microseconds: sent back as it came, never through `Date`. */
  updatedAt: string;
}

export interface BookNoteInput {
  fromPage?: number;
  toPage?: number;
  line?: number;
  bodyMarkdown: string;
}

export interface BookWithNotes {
  id: number;
  title: string;
  subtitle?: string;
  authors: Author[];
  /** How many notes the caller has on the book. */
  notes: number;
}

/** Same limits as the API (`LibraryRules.MaxPage`, `BookNoteRules.MaxLine`). */
export const NOTE_LIMITS = { page: 10_000, line: 200 } as const;

const BASE = "/book-notes";

export const bookNoteKeys = {
  all: ["book-notes"] as const,
  list: (bookId: number, userId?: number) => ["book-notes", "list", bookId, userId] as const,
  books: (userId?: number) => ["book-notes", "books", userId] as const,
};

export const bookNotesApi = {
  /** In the order of the server. */
  list: async (bookId: number, signal?: AbortSignal) =>
    (await api.get<{ notes: BookNote[] }>(`${BASE}?bookId=${bookId}`, signal)).notes,
  books: async (signal?: AbortSignal) =>
    (await api.get<{ books: BookWithNotes[] }>(`${BASE}/books`, signal)).books,
  /** The own notes on a book as Markdown. */
  download: (bookId: number, language: "de" | "en") =>
    api.download(`${BASE}/markdown?bookId=${bookId}&language=${language}`, "notes.md"),
  create: (bookId: number, note: BookNoteInput) => api.post<BookNote>(BASE, { bookId, ...note }),
  /** Replaces reference and text; `updatedAt` as it was loaded. */
  update: (id: string, note: BookNoteInput, updatedAt: string) =>
    api.put<BookNote>(`${BASE}/${id}`, { ...note, updatedAt }),
  remove: (id: string) => api.delete<void>(`${BASE}/${id}`),
};

/** After a note was written or deleted. */
export function refreshBookNotes(queryClient: QueryClient) {
  void queryClient.invalidateQueries({ queryKey: bookNoteKeys.all });
}
