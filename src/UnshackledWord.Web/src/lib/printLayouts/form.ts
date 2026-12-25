import { checkIsbn } from "./isbn";
import type { BookStart, PrintLayout, PrintLayoutProblem, SavePrintLayoutRequest } from "./types";

/** One ISBN field; `key` keeps the row identity while rows are added and removed. */
export interface IsbnRow {
  key: number;
  value: string;
}

/** The form as typed: numbers stay text until they are sent. */
export interface PrintLayoutDraft {
  name: string;
  isbns: IsbnRow[];
  firstPage: string;
  lastPage: string;
  columnsPerPage: string;
  linesPerColumn: string;
  columnWidth: string;
  versePerLine: boolean;
  bookStart: BookStart;
  evenPagesLeft: boolean;
  openEstimatedPages: boolean;
  chapterInMargin: boolean;
  indentParagraphs: boolean;
  /** `chapterRanges` text; something else while the typed list is wrong, which the server refuses. */
  versePerLineChapters: string;
}

let rowKey = 0;
export const isbnRow = (value = ""): IsbnRow => ({ key: ++rowKey, value });

export function newDraft(language: string): PrintLayoutDraft {
  return draftFrom(
    {
      name: "",
      isbns: [],
      firstPage: 1,
      lastPage: 0,
      columnsPerPage: 2,
      linesPerColumn: 50,
      columnWidthEm: 19,
      versePerLine: false,
      bookStart: "continuous",
      evenPagesLeft: true,
      openEstimatedPages: false,
      chapterInMargin: false,
      indentParagraphs: false,
      versePerLineChapters: "",
    },
    language,
  );
}

export function draftFrom(
  layout: SavePrintLayoutRequest | PrintLayout,
  language: string,
): PrintLayoutDraft {
  const width = String(layout.columnWidthEm);
  return {
    name: layout.name,
    isbns: layout.isbns.length > 0 ? layout.isbns.map((value) => isbnRow(value)) : [isbnRow()],
    firstPage: String(layout.firstPage),
    lastPage: layout.lastPage ? String(layout.lastPage) : "",
    columnsPerPage: String(layout.columnsPerPage),
    linesPerColumn: String(layout.linesPerColumn),
    columnWidth: language.startsWith("de") ? width.replace(".", ",") : width,
    versePerLine: layout.versePerLine,
    bookStart: layout.bookStart,
    evenPagesLeft: layout.evenPagesLeft,
    openEstimatedPages: layout.openEstimatedPages,
    chapterInMargin: layout.chapterInMargin,
    indentParagraphs: layout.indentParagraphs,
    versePerLineChapters: layout.versePerLineChapters,
  };
}

/** A whole number, else 0, which the server refuses with the code of that field. */
const integer = (text: string) => (/^\s*\d{1,9}\s*$/.test(text) ? Number(text) : 0);

export function toRequest(draft: PrintLayoutDraft): SavePrintLayoutRequest {
  const width = Number(draft.columnWidth.trim().replace(",", "."));
  return {
    name: draft.name,
    isbns: draft.isbns.map((row) => row.value).filter((value) => value.trim() !== ""),
    firstPage: integer(draft.firstPage),
    lastPage: integer(draft.lastPage),
    columnsPerPage: integer(draft.columnsPerPage),
    linesPerColumn: integer(draft.linesPerColumn),
    columnWidthEm: Number.isFinite(width) && Math.abs(width) < 1000 ? width : 0,
    versePerLine: draft.versePerLine,
    bookStart: draft.bookStart,
    evenPagesLeft: draft.evenPagesLeft,
    openEstimatedPages: draft.openEstimatedPages,
    chapterInMargin: draft.chapterInMargin,
    indentParagraphs: draft.indentParagraphs,
    versePerLineChapters: draft.versePerLineChapters,
  };
}

export type ProblemField =
  | "name"
  | "pages"
  | "columnsPerPage"
  | "linesPerColumn"
  | "columnWidth"
  | "bookStart"
  | "verseChapters"
  | "isbns"
  | "form";

const FIELDS: Record<string, ProblemField> = {
  name: "name",
  pageRange: "pages",
  recordedPagesOutside: "pages",
  columnsPerPage: "columnsPerPage",
  linesPerColumn: "linesPerColumn",
  columnWidth: "columnWidth",
  bookStart: "bookStart",
  verseChapters: "verseChapters",
  tooManyIsbns: "isbns",
  isbnFormat: "isbns",
  isbnCheckDigit: "isbns",
  isbnInUse: "isbns",
};

/** Where the error of a code is shown; unknown codes, `notAllowed`, `notFound` and `tooManyProposedLayouts` at the form. */
export const problemField = (code: string): ProblemField => FIELDS[code] ?? "form";

/** The ISBN row a problem is about; undefined if it names none of the rows. */
export function problemRow(
  problem: PrintLayoutProblem,
  rows: readonly IsbnRow[],
): number | undefined {
  if (problemField(problem.code) !== "isbns" || problem.isbn === undefined) return undefined;
  return rows.find((row) => {
    if (row.value === problem.isbn) return true;
    const check = checkIsbn(row.value);
    return "isbn13" in check && check.isbn13 === problem.isbn;
  })?.key;
}
