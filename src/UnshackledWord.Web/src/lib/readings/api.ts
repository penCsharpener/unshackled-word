import type { QueryClient } from "@tanstack/react-query";
import { ApiError, api } from "@/lib/api";
import { libraryKeys } from "@/lib/library/api";
import { dropPicks } from "@/lib/library/refresh";
import type { Book } from "@/lib/library/types";
import { inTimeZone } from "@/lib/timeZone";
import type { CreateReading, EntryInput, Reading, ReadingChange } from "./types";

const BASE = "/book-readings";

/** React Query keys of the readings; every view of them (book page, "Meine Bücher", dashboard) uses these. */
export const readingKeys = {
  all: ["readings"] as const,
  lists: ["readings", "list"] as const,
  list: (userId?: number) => ["readings", "list", userId] as const,
  /** The open ones only, as the dashboard asks for them; below `lists`, so a write reloads it too. */
  open: (userId?: number) => ["readings", "list", userId, "open"] as const,
  one: (id: number, userId?: number) => ["readings", "one", id, userId] as const,
};

/** Study goals; below `readingKeys.all`, as their numbers are those of the readings. */
export const goalKeys = {
  all: ["readings", "goals"] as const,
  lists: ["readings", "goals", "list"] as const,
  list: (userId?: number) => ["readings", "goals", "list", userId] as const,
  open: (userId?: number) => ["readings", "goals", "list", userId, "open"] as const,
  one: (id: number, userId?: number) => ["readings", "goals", "one", id, userId] as const,
};

/** The code of a refused call (`pages`, `readOn`, `readingClosed`, ...), else undefined. */
export function readingProblem(error: unknown): string | undefined {
  if (!(error instanceof ApiError) || !error.body) return undefined;
  try {
    const body = JSON.parse(error.body) as { code?: unknown };
    return typeof body.code === "string" ? body.code : undefined;
  } catch {
    return undefined;
  }
}

const zoned = <T>(call: (timeZone: string) => Promise<T>) =>
  inTimeZone(call, (error) => readingProblem(error) === "timeZone");
const query = (timeZone: string) => `timeZone=${encodeURIComponent(timeZone)}`;

export const readingsApi = {
  /** Without entries; `open` are ordered by the latest activity. */
  list: async (signal?: AbortSignal, state?: "open") =>
    (
      await zoned((zone) =>
        api.get<{ readings: Reading[] }>(
          `${BASE}?${state ? `state=${state}&` : ""}${query(zone)}`,
          signal,
        ),
      )
    ).readings,
  /** Null when there is none. */
  one: async (id: number, signal?: AbortSignal) => {
    try {
      return await zoned((zone) => api.get<Reading>(`${BASE}/${id}?${query(zone)}`, signal));
    } catch (error) {
      if (error instanceof ApiError && error.status === 404) return null;
      throw error;
    }
  },
  create: (body: CreateReading) =>
    zoned((timeZone) => api.post<Reading>(BASE, { ...body, timeZone })),
  update: (id: number, body: ReadingChange) =>
    zoned((timeZone) => api.put<Reading>(`${BASE}/${id}`, { ...body, timeZone })),
  remove: (id: number) => api.delete<void>(`${BASE}/${id}`),
  addEntry: (id: number, body: EntryInput) =>
    zoned((timeZone) => api.post<Reading>(`${BASE}/${id}/entries`, { ...body, timeZone })),
  updateEntry: (id: number, entryId: number, body: EntryInput) =>
    zoned((timeZone) =>
      api.put<Reading>(`${BASE}/${id}/entries/${entryId}`, { ...body, timeZone }),
    ),
  deleteEntry: (id: number, entryId: number) =>
    zoned((zone) => api.delete<Reading>(`${BASE}/${id}/entries/${entryId}?${query(zone)}`)),
};

/** After a change that has no reading as its answer: every view of the readings and the books loads again. */
export function refreshReadings(queryClient: QueryClient) {
  dropPicks(queryClient);
  void queryClient.invalidateQueries({ queryKey: readingKeys.all });
  void queryClient.invalidateQueries({ queryKey: libraryKeys.books });
}

/** Puts the answer of a write on screen at once and lets the lists and the books load again. */
export function storeReading(queryClient: QueryClient, reading: Reading, userId?: number) {
  dropPicks(queryClient);
  queryClient.setQueryData(readingKeys.one(reading.id, userId), reading);
  queryClient.setQueryData<Book | null>(libraryKeys.book(reading.book.id, userId), (book) =>
    book ? { ...book, reading: { id: reading.id, state: reading.state } } : book,
  );
  void queryClient.invalidateQueries({ queryKey: readingKeys.lists });
  void queryClient.invalidateQueries({ queryKey: goalKeys.all });
  void queryClient.invalidateQueries({ queryKey: libraryKeys.books });
}
