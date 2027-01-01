// Mirrors `Domain.WebApi/Books/ReadingContracts.cs` (roadmap 0047); nulls are omitted.
import type { Author } from "@/lib/library/types";

export type ReadingState = "open" | "finished" | "abandoned";

export interface ReadingEntry {
  id: number;
  /** `yyyy-MM-dd`; missing for "vorher gelesen", then `before` is true. */
  readOn?: string;
  before?: boolean;
  fromPage: number;
  toPage: number;
  /** Pages of the reader's range that no earlier entry covers. */
  newPages: number;
}

export interface ReadingSpeed {
  /** New pages per day, one decimal. */
  pages: number;
  /** `yyyy-MM-dd`; missing without a forecast. */
  finishOn?: string;
}

export interface ReadingDue {
  /** `yyyy-MM-dd` */
  on: string;
  /** Missing once the date has passed. */
  pagesPerDay?: number;
  today: number;
  overdueDays: number;
}

export type NoForecast = "tooFewReadingDays" | "noRecentReading" | "tooFarAhead";

/** The numbers of a reading or a study goal; closed ones have no speeds and no due. */
export interface ReadingNumbers {
  pagesTotal: number;
  pagesRead: number;
  pagesRemaining: number;
  readingDays: number;
  perCalendarDay?: ReadingSpeed;
  perReadingDay?: ReadingSpeed;
  noForecast?: NoForecast;
  due?: ReadingDue;
}

export interface Reading {
  id: number;
  state: ReadingState;
  /** The reader's own range. */
  fromPage: number;
  toPage: number;
  dueDate?: string;
  closedOn?: string;
  createdAt: string;
  book: {
    id: number;
    title: string;
    subtitle?: string;
    authors: Author[];
    /** As the library has them today. */
    firstPage: number;
    lastPage: number;
  };
  numbers: ReadingNumbers;
  /** Newest first, "vorher gelesen" last; not in the list. */
  entries?: ReadingEntry[];
  /** Where to go on; not in the list and missing once every page is read. */
  nextPage?: number;
}

export interface CreateReading {
  bookId: number;
  state?: "open" | "finished";
}

/** Replaces all of it, so the unchanged values are sent too. */
export interface ReadingChange {
  fromPage: number;
  toPage: number;
  dueDate?: string;
  state: ReadingState;
}

export interface EntryInput {
  fromPage: number;
  toPage: number;
  readOn?: string;
  before?: boolean;
}
