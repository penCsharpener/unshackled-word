import { vi } from "vitest";
import { libraryApi } from "@/lib/library/api";
import type { Book } from "@/lib/library/types";
import { readingsApi } from "@/lib/readings/api";
import { studyGoalsApi } from "@/lib/readings/goals";
import type { StudyGoal } from "@/lib/readings/goalTypes";
import { localToday } from "@/lib/readings/rules";
import type { Reading, ReadingEntry, ReadingState } from "@/lib/readings/types";
import { BOOK, refusal } from "./fakeReadings";

export const DOGMATICS: Book = { ...BOOK, id: 1, title: "Grundriss der Dogmatik" };
export const HISTORY: Book = { ...BOOK, id: 2, title: "Kirchengeschichte", lastPage: 200 };

interface Held {
  id: number;
  book: Book;
  state: ReadingState;
  entries: ReadingEntry[];
}

interface HeldGoal {
  id: number;
  name: string;
  dueDate: string;
  state: ReadingState;
  readingIds: number[];
}

export interface GoalStart {
  /** Readings by book, with pages read on an earlier day. */
  readings?: { book: Book; state?: ReadingState; read?: number }[];
  goals?: Partial<HeldGoal>[];
}

/** Books, readings and study goals in memory behind spies on the three APIs; 25 pages a day. */
export function fakeGoals({ readings = [], goals = [] }: GoalStart = {}) {
  const held: Held[] = readings.map(({ book, state = "open", read = 0 }, index) => ({
    id: index + 1,
    book,
    state,
    entries: read
      ? [{ id: 900 + index, readOn: "2027-01-01", fromPage: 1, toPage: read, newPages: read }]
      : [],
  }));
  const stored: HeldGoal[] = goals.map((goal, index) => ({
    id: index + 1,
    name: "Examen",
    dueDate: "2999-01-01",
    state: "open",
    readingIds: [],
    ...goal,
  }));

  const pages = ({ book, state, entries }: Held) => {
    const total = book.lastPage - book.firstPage + 1;
    const read =
      state === "finished" ? total : entries.reduce((sum, entry) => sum + entry.newPages, 0);
    return { pagesTotal: total, pagesRead: read, pagesRemaining: total - read };
  };
  const reading = (one: Held): Reading => ({
    id: one.id,
    state: one.state,
    fromPage: one.book.firstPage,
    toPage: one.book.lastPage,
    createdAt: "2027-01-01T00:00:00Z",
    book: one.book,
    numbers: { ...pages(one), readingDays: 0 },
    entries: [...one.entries].reverse(),
    nextPage: (one.entries.at(-1)?.toPage ?? 0) + 1,
  });
  const goal = (one: HeldGoal): StudyGoal => {
    const members = held.filter((candidate) => one.readingIds.includes(candidate.id));
    const counted = members.filter((member) => member.state !== "abandoned").map(pages);
    const sum = (key: "pagesTotal" | "pagesRead" | "pagesRemaining") =>
      counted.reduce((all, part) => all + part[key], 0);
    const today = members
      .flatMap((member) => member.entries)
      .reduce((all, entry) => all + (entry.readOn === localToday() ? entry.newPages : 0), 0);
    return {
      id: one.id,
      name: one.name,
      dueDate: one.dueDate,
      state: one.state,
      createdAt: "2027-01-01T00:00:00Z",
      numbers: {
        pagesTotal: sum("pagesTotal"),
        pagesRead: sum("pagesRead"),
        pagesRemaining: sum("pagesRemaining"),
        readingDays: 0,
        due:
          one.state === "open" && counted.length > 0
            ? { on: one.dueDate, pagesPerDay: 25, today, overdueDays: 0 }
            : undefined,
      },
      readings: members.map((member) => ({
        readingId: member.id,
        state: member.state,
        fromPage: member.book.firstPage,
        toPage: member.book.lastPage,
        pagesTotal: pages(member).pagesTotal,
        pagesRead: pages(member).pagesRead,
        book: member.book,
        dueAfterGoal: false,
      })),
    };
  };
  const find = (id: number) => {
    const one = stored.find((candidate) => candidate.id === id);
    if (!one) throw refusal(404, "notFound");
    return one;
  };
  const join = (bookIds: number[], had: number[]) =>
    bookIds.flatMap((bookId) => {
      const mine = held.filter((one) => one.book.id === bookId);
      const kept = mine.filter((one) => had.includes(one.id));
      if (kept.length) return kept.map((one) => one.id);
      const taken = mine.find((one) => one.state !== "abandoned");
      if (taken) return [taken.id];
      const book = [DOGMATICS, HISTORY].find((candidate) => candidate.id === bookId);
      if (!book) throw refusal(400, "unknownBook");
      held.push({ id: held.length + 1, book, state: "open", entries: [] });
      return [held.length];
    });

  vi.spyOn(libraryApi, "books").mockResolvedValue({
    books: [DOGMATICS, HISTORY],
    total: 2,
    page: 1,
    pageSize: 50,
  });
  vi.spyOn(libraryApi, "book").mockImplementation(async (id) => {
    const own = held.find((one) => one.book.id === id);
    const book = own?.book ?? [DOGMATICS, HISTORY].find((one) => one.id === id);
    return book ? { ...book, reading: own && { id: own.id, state: own.state } } : null;
  });
  vi.spyOn(readingsApi, "list").mockImplementation(async () => held.map(reading));
  vi.spyOn(readingsApi, "one").mockImplementation(async (id) => {
    const one = held.find((candidate) => candidate.id === id);
    return one ? reading(one) : null;
  });
  vi.spyOn(readingsApi, "addEntry").mockImplementation(async (id, input) => {
    const one = held[id - 1] as Held;
    const covered = one.entries.reduce((last, entry) => Math.max(last, entry.toPage), 0);
    one.entries.push({
      ...input,
      id: 500 + one.entries.length,
      newPages: Math.max(0, input.toPage - Math.max(covered, input.fromPage - 1)),
    });
    return reading(one);
  });
  return {
    held,
    stored,
    list: vi
      .spyOn(studyGoalsApi, "list")
      .mockImplementation(async () => stored.map((one) => goal(one))),
    one: vi.spyOn(studyGoalsApi, "one").mockImplementation(async (id) => {
      const one = stored.find((candidate) => candidate.id === id);
      return one ? goal(one) : null;
    }),
    create: vi.spyOn(studyGoalsApi, "create").mockImplementation(async (input) => {
      const one: HeldGoal = {
        id: stored.length + 1,
        name: input.name,
        dueDate: input.dueDate,
        state: "open",
        readingIds: join(input.bookIds, []),
      };
      stored.push(one);
      return goal(one);
    }),
    update: vi.spyOn(studyGoalsApi, "update").mockImplementation(async (id, change) => {
      const one = find(id);
      Object.assign(one, {
        name: change.name,
        dueDate: change.dueDate,
        state: change.state,
        readingIds: join(change.bookIds, one.readingIds),
      });
      return goal(one);
    }),
    remove: vi.spyOn(studyGoalsApi, "remove").mockImplementation(async (id) => {
      stored.splice(stored.indexOf(find(id)), 1);
    }),
  };
}
