import { vi } from "vitest";
import { type BookNote, type BookNoteInput, bookNotesApi } from "@/lib/bookNotes/api";
import { BOOK, refusal } from "./fakeReadings";

export const note = (values: Partial<BookNote> & { id: string }): BookNote => {
  const bodyMarkdown = values.bodyMarkdown ?? `Text ${values.id}`;
  return {
    bookId: BOOK.id,
    bodyMarkdown,
    bodyLinked: bodyMarkdown,
    createdAt: "2027-01-01T10:00:00.000001Z",
    updatedAt: "2027-01-01T10:00:00.000001Z",
    ...values,
  };
};

const order = (a: BookNote, b: BookNote) =>
  (a.fromPage ?? 0) - (b.fromPage ?? 0) || (a.line ?? 0) - (b.line ?? 0);

/** Notes in memory behind spies on `bookNotesApi`, in the order of the server; call after `fakeReadings`. */
export function fakeBookNotes(...start: BookNote[]) {
  let next = 0;
  const store = [...start];
  const find = (id: string) => {
    const found = store.findIndex((entry) => entry.id === id);
    if (found < 0) throw refusal(404, "notFound");
    return found;
  };
  const written = (id: string, input: BookNoteInput, updatedAt: string) =>
    note({ id, ...input, bodyLinked: input.bodyMarkdown, updatedAt });
  return {
    store,
    list: vi.spyOn(bookNotesApi, "list").mockImplementation(async () => [...store].sort(order)),
    books: vi.spyOn(bookNotesApi, "books").mockImplementation(async () => []),
    create: vi.spyOn(bookNotesApi, "create").mockImplementation(async (_, input) => {
      const saved = written(`new-${++next}`, input, "2027-01-02T10:00:00.000002Z");
      store.push(saved);
      return saved;
    }),
    update: vi.spyOn(bookNotesApi, "update").mockImplementation(async (id, input, updatedAt) => {
      const index = find(id);
      if (store[index]?.updatedAt !== updatedAt) throw refusal(409, "noteChanged");
      const saved = written(id, input, "2027-01-03T10:00:00.000003Z");
      store[index] = saved;
      return saved;
    }),
    remove: vi.spyOn(bookNotesApi, "remove").mockImplementation(async (id) => {
      store.splice(find(id), 1);
    }),
  };
}
