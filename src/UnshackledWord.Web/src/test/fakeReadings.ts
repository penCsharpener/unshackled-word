import { vi } from "vitest";
import { ApiError } from "@/lib/api";
import { bookNotesApi } from "@/lib/bookNotes/api";
import { libraryApi } from "@/lib/library/api";
import type { Book } from "@/lib/library/types";
import { readingsApi } from "@/lib/readings/api";
import { studyGoalsApi } from "@/lib/readings/goals";
import type {
  EntryInput,
  Reading,
  ReadingEntry,
  ReadingNumbers,
  ReadingState,
} from "@/lib/readings/types";

export const refusal = (status: number, code: string) =>
  new ApiError(status, code, JSON.stringify({ code }));

export const BOOK: Book = {
  id: 7,
  title: "Grundriss der Dogmatik",
  authors: [{ id: 2, lastName: "Berkhof", firstName: "Louis" }],
  firstPage: 1,
  lastPage: 100,
  isbns: [],
  canEdit: false,
};

interface Stored {
  id: number;
  state: ReadingState;
  fromPage: number;
  toPage: number;
  dueDate?: string;
  closedOn?: string;
  entries: Omit<ReadingEntry, "newPages">[];
  /** Replaces numbers the fake does not calculate (speeds, due). */
  numbers?: Partial<ReadingNumbers>;
}

export interface Start {
  state?: ReadingState;
  dueDate?: string;
  closedOn?: string;
  entries?: Omit<ReadingEntry, "newPages">[];
  numbers?: Partial<ReadingNumbers>;
}

/**
 * Readings of one book in memory, behind spies on `readingsApi` and `libraryApi.book`: the numbers, the new pages and
 * the next page as the server answers them.
 */
export function fakeReadings(book: Book = BOOK, ...start: Start[]) {
  let nextId = 100;
  const store: Stored[] = start.map((reading, index) => ({
    id: index + 1,
    state: "open",
    fromPage: book.firstPage,
    toPage: book.lastPage,
    ...reading,
    entries: [...(reading.entries ?? [])],
  }));

  const answer = (stored: Stored): Reading => {
    const seen = new Set<number>();
    const ordered = [...stored.entries].sort(
      (a, b) => (a.readOn ?? "").localeCompare(b.readOn ?? "") || a.id - b.id,
    );
    const entries = ordered.map((entry) => {
      let newPages = 0;
      const last = Math.min(entry.toPage, stored.toPage);
      for (let page = Math.max(entry.fromPage, stored.fromPage); page <= last; page++) {
        if (!seen.has(page)) newPages++;
        seen.add(page);
      }
      return { ...entry, newPages };
    });
    const total = stored.toPage - stored.fromPage + 1;
    const read = stored.state === "finished" ? total : seen.size;
    let next: number | undefined;
    const after = (ordered.at(-1)?.toPage ?? stored.fromPage - 1) + 1;
    for (const from of [Math.max(after, stored.fromPage), stored.fromPage]) {
      for (let page = from; next === undefined && page <= stored.toPage; page++) {
        if (!seen.has(page)) next = page;
      }
    }
    return {
      ...stored,
      createdAt: "2027-01-01T00:00:00Z",
      book,
      numbers: {
        pagesTotal: total,
        pagesRead: read,
        pagesRemaining: total - read,
        readingDays: 0,
        ...stored.numbers,
      },
      entries: entries.reverse(),
      nextPage: next,
    };
  };
  const find = (id: number) => {
    const stored = store.find((reading) => reading.id === id);
    if (!stored) throw refusal(404, "notFound");
    return stored;
  };
  const record = (input: EntryInput) => ({ id: nextId++, ...input });

  const api = {
    one: vi.spyOn(readingsApi, "one").mockImplementation(async (id) => {
      const stored = store.find((reading) => reading.id === id);
      return stored ? answer(stored) : null;
    }),
    list: vi
      .spyOn(readingsApi, "list")
      .mockImplementation(async () =>
        store.map((stored) => ({ ...answer(stored), entries: undefined, nextPage: undefined })),
      ),
    create: vi.spyOn(readingsApi, "create").mockImplementation(async ({ state = "open" }) => {
      const stored: Stored = {
        id: store.length + 1,
        state,
        fromPage: book.firstPage,
        toPage: book.lastPage,
        closedOn: state === "open" ? undefined : "2027-01-07",
        entries: [],
      };
      store.push(stored);
      return answer(stored);
    }),
    update: vi.spyOn(readingsApi, "update").mockImplementation(async (id, change) => {
      const stored = find(id);
      Object.assign(stored, change, {
        closedOn: change.state === "open" ? undefined : "2027-01-07",
      });
      return answer(stored);
    }),
    remove: vi.spyOn(readingsApi, "remove").mockImplementation(async (id) => {
      store.splice(store.indexOf(find(id)), 1);
    }),
    addEntry: vi.spyOn(readingsApi, "addEntry").mockImplementation(async (id, input) => {
      const stored = find(id);
      stored.entries.push(record(input));
      return answer(stored);
    }),
    updateEntry: vi
      .spyOn(readingsApi, "updateEntry")
      .mockImplementation(async (id, entryId, input) => {
        const stored = find(id);
        stored.entries = stored.entries.map((entry) =>
          entry.id === entryId ? { id: entryId, ...input } : entry,
        );
        return answer(stored);
      }),
    deleteEntry: vi.spyOn(readingsApi, "deleteEntry").mockImplementation(async (id, entryId) => {
      const stored = find(id);
      stored.entries = stored.entries.filter((entry) => entry.id !== entryId);
      return answer(stored);
    }),
  };
  vi.spyOn(studyGoalsApi, "list").mockResolvedValue([]);
  // no notes; `fakeBookNotes` replaces this
  vi.spyOn(bookNotesApi, "list").mockResolvedValue([]);
  vi.spyOn(bookNotesApi, "books").mockResolvedValue([]);
  vi.spyOn(libraryApi, "book").mockImplementation(async () => {
    const own = store.find((reading) => reading.state === "open") ?? store.at(-1);
    return { ...book, reading: own && { id: own.id, state: own.state } };
  });
  return { ...api, store };
}
