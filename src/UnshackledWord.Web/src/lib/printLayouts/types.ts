import type { PrintPageData } from "./page";

// Printed editions (roadmap 0040.8): mirrors `Domain.WebApi/PrintLayouts/PrintLayoutContracts.cs`; nulls are omitted by the API.

export const BOOK_STARTS = ["continuous", "newPage", "newLeftPage", "newRightPage"] as const;
export type BookStart = (typeof BOOK_STARTS)[number];

export type PrintLayoutState = "proposed" | "active" | "rejected";

/** Limits of `PrintLayoutRules` (server), used in the hints and messages of the form. */
export const PRINT_LAYOUT_LIMITS = {
  nameLength: 120,
  maxPage: 10_000,
  minLines: 30,
  maxLines: 70,
  minWidth: 16,
  maxWidth: 44,
  isbns: 50,
  proposed: 10,
} as const;

export interface PrintLayout {
  id: number;
  name: string;
  firstPage: number;
  lastPage: number;
  columnsPerPage: number;
  linesPerColumn: number;
  columnWidthEm: number;
  versePerLine: boolean;
  bookStart: BookStart;
  evenPagesLeft: boolean;
  openEstimatedPages: boolean;
  chapterInMargin: boolean;
  indentParagraphs: boolean;
  /** Chapters in which every verse starts a new line (`lib/bible/chapterRanges`); "" for none. */
  versePerLineChapters: string;
  state: PrintLayoutState;
  /** 13 digits each. */
  isbns: string[];
  recordedPages: number;
  updatedAt: string;
  /** True if the signed-in caller created the edition; omitted otherwise. */
  own?: boolean;
  /** Why a maintainer rejected the edition. */
  reason?: string;
}

export type SavePrintLayoutRequest = Pick<
  PrintLayout,
  | "name"
  | "firstPage"
  | "lastPage"
  | "columnsPerPage"
  | "linesPerColumn"
  | "columnWidthEm"
  | "versePerLine"
  | "bookStart"
  | "evenPagesLeft"
  | "openEstimatedPages"
  | "chapterInMargin"
  | "indentParagraphs"
  | "versePerLineChapters"
  | "isbns"
>;

/** Body of a refused request (`PrintLayoutProblem`); `code` is what the frontend translates. */
export interface PrintLayoutProblem {
  code: string;
  message?: string;
  /** As entered (`isbnFormat`, `isbnCheckDigit`) or as 13 digits (`isbnInUse`). */
  isbn?: string;
  printLayoutId?: number;
  printLayoutName?: string;
  /** `recordedPagesOutside`. */
  pages?: number;
  /** The word at fault (`unknownWord`, `breakDuplicate`, `breakOutsidePage`, `columnOrder`). */
  hebRefId?: number;
  position?: number;
  /** `columnOrder`: the start that does not fit, and the recorded one it contradicts. */
  page?: number;
  column?: number;
  otherPage?: number;
  otherColumn?: number;
  /** `stale`: the page as it is now. */
  current?: PrintPageData;
}

/** `GET printLayouts/{id}/columns` (roadmap 0040.9): the start of every column, by page and column. */
export interface PrintColumns {
  printLayoutId: number;
  columns: {
    page: number;
    column: number;
    hebRefId: number;
    position: number;
    estimated: boolean;
    /** A recorded column a maintainer should look at; it may contradict its neighbours. */
    check?: boolean;
  }[];
  unplaced?: number;
  breaks?: { hebRefId: number; position: number; emptyLinesBefore?: number }[];
  /** Pages that end early. */
  lineCounts?: { page: number; lineCount: number }[];
}

/** Pages an edition has in total, recorded or not. */
export const pageCount = (layout: Pick<PrintLayout, "firstPage" | "lastPage">) =>
  layout.lastPage - layout.firstPage + 1;
