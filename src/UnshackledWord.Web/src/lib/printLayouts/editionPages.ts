/**
 * Which part of a printed edition has to be laid out for a Bible book, and where its recorded or estimated column starts
 * lie in the loaded words (roadmap 0040.9f). Pure: no React, no DOM.
 */
import type { BookGeometry, BookWord, FixedPage } from "@/lib/bible/bookLayout";
import type { PrintColumns, PrintLayout } from "./types";

/** The page of an edition, in place of the reader's own settings. */
export const geometryOf = (edition: PrintLayout): BookGeometry => ({
  columns: edition.columnsPerPage === 1 ? 1 : 2,
  linesPerColumn: edition.linesPerColumn,
  columnWidth: edition.columnWidthEm,
  versePerLine: edition.versePerLine,
  versePerLineChapters: edition.versePerLineChapters,
  chapterInMargin: edition.chapterInMargin,
  indentParagraphs: edition.indentParagraphs,
});

/** A word of Elb1871 as one number in reading order. */
const keyOf = (hebRefId: number, position: number) => hebRefId * 1000 + position;
const bookOfKey = (key: number) => Math.floor(key / 1_000_000_000);
/** The first word of a Bible book. */
const bookKey = (bookId: number) => keyOf(bookId * 1_000_000 + 1001, 1);

interface Column {
  page: number;
  /** Absent: a recorded start that contradicts its neighbours; its place is filled from them. */
  key?: number;
  estimated: boolean;
}

/** The columns with the starts that do not grow taken out (only recorded ones marked for checking can do that). */
function ordered(columns: PrintColumns["columns"]): Column[] {
  // the next start nobody doubts, for every column
  const next: number[] = new Array(columns.length);
  let following = Number.POSITIVE_INFINITY;
  for (let i = columns.length - 1; i >= 0; i--) {
    next[i] = following;
    const column = columns[i] as PrintColumns["columns"][number];
    if (!column.check) following = keyOf(column.hebRefId, column.position);
  }
  let last = 0;
  return columns.map((column, i) => {
    const key = keyOf(column.hebRefId, column.position);
    const { page, estimated } = column;
    if (column.check && (key < last || key >= (next[i] as number))) return { page, estimated };
    last = key;
    return { page, estimated, key };
  });
}

export const isLeftPage = (page: number, evenPagesLeft: boolean) =>
  (page % 2 === 0) === evenPagesLeft;

export interface EditionWindow {
  /** Bible books with words on the pages, first and last. */
  firstBook: number;
  lastBook: number;
  /** Whole spreads holding the Bible book, page by page. */
  pages: {
    number: number;
    side: "left" | "right";
    estimated: boolean;
    keys: (number | undefined)[];
  }[];
  /** Start of the column after the last page; absent: the text ends there. */
  after?: number;
  hasPrevious: boolean;
  hasNext: boolean;
}

/** The pages to lay out for a Bible book: every page with words of it, and the other page of each spread. */
export function editionWindow(
  edition: Pick<PrintLayout, "evenPagesLeft">,
  data: PrintColumns,
  bookId: number,
  lastBookId: number,
): EditionWindow | undefined {
  const columns = ordered(data.columns);
  const first = columns[0];
  const final = columns[columns.length - 1];
  if (!first || !final) return undefined;
  const start = bookKey(bookId);
  const end = bookKey(bookId + 1);
  let from = 0;
  let to = 0;
  columns.forEach(({ key }, i) => {
    if (key === undefined) return;
    if (key <= start) from = i;
    if (key < end) to = i;
  });
  const left = (page: number) => isLeftPage(page, edition.evenPagesLeft);
  let low = (columns[from] as Column).page;
  let high = (columns[to] as Column).page;
  if (!left(low) && low > first.page) low--;
  if (left(high) && high < final.page) high++;
  const firstOn = (page: number) => columns.findIndex((c) => c.page === page);
  // the window starts and ends at a column whose start is known
  while (low > first.page && columns[firstOn(low)]?.key === undefined) low--;
  let afterAt = columns.findIndex((c) => c.page > high);
  while (afterAt >= 0 && columns[afterAt]?.key === undefined) {
    high = (columns[afterAt] as Column).page;
    afterAt = columns.findIndex((c) => c.page > high);
  }
  const after = afterAt < 0 ? undefined : columns[afterAt]?.key;

  const pages: EditionWindow["pages"] = [];
  for (const column of columns) {
    if (column.page < low || column.page > high) continue;
    let page = pages[pages.length - 1];
    if (page?.number !== column.page) {
      const side = left(column.page) ? "left" : "right";
      page = { number: column.page, side, estimated: false, keys: [] };
      pages.push(page);
    }
    page.keys.push(column.key);
    page.estimated ||= column.estimated;
  }
  const openKey = pages[0]?.keys[0] ?? bookKey(bookId);
  let lastBook = lastBookId;
  if (after !== undefined) {
    lastBook = bookOfKey(after);
    if (after === bookKey(lastBook)) lastBook--;
  }
  return {
    firstBook: Math.min(bookId, bookOfKey(openKey)),
    lastBook: Math.max(bookId, lastBook),
    pages,
    after,
    hasPrevious: low > first.page,
    hasNext: high < final.page,
  };
}

export interface PageStatus {
  number: number;
  /** Columns of the page, and how many of them are recorded or recorded but to be checked. */
  columns: number;
  recorded: number;
  check: number;
  /** Elb1871 verse the page begins with; computed if `estimated`. */
  hebRefId: number;
  estimated: boolean;
}

/** Every Bible book with the pages that hold words of it; a page shared by several books is listed under each. */
export function pagesByBook(
  data: PrintColumns,
  lastBookId: number,
): { bookId: number; pages: PageStatus[] }[] {
  const starts = ordered(data.columns);
  // where the text of each column ends: the next start nobody doubts
  const ends: (number | undefined)[] = new Array(starts.length);
  let following: number | undefined;
  for (let i = starts.length - 1; i >= 0; i--) {
    ends[i] = following;
    following = starts[i]?.key ?? following;
  }
  const books = new Map<number, PageStatus[]>();
  let page: PageStatus | undefined;
  let start = bookKey(1);
  data.columns.forEach((column, i) => {
    if (page?.number !== column.page) {
      const { hebRefId, estimated } = column;
      page = { number: column.page, columns: 0, recorded: 0, check: 0, hebRefId, estimated };
    }
    page.columns++;
    if (!column.estimated) page.recorded++;
    if (column.check) page.check++;
    start = starts[i]?.key ?? start;
    const end = ends[i];
    let last = end === undefined ? lastBookId : bookOfKey(end);
    if (end === bookKey(last)) last--;
    for (let bookId = bookOfKey(start); bookId <= last; bookId++) {
      const pages = books.get(bookId);
      if (!pages) books.set(bookId, [page]);
      else if (pages[pages.length - 1] !== page) pages.push(page);
    }
  });
  return [...books]
    .map(([bookId, pages]) => ({ bookId, pages }))
    .sort((a, b) => a.bookId - b.bookId);
}

/** Where a printed page begins: the Bible book and chapter to open for it. `last`: its last column. */
export function startOfPage(data: PrintColumns, page: number, last = false) {
  const columns = data.columns.filter((c) => c.page === page);
  const column = columns[last ? columns.length - 1 : 0];
  if (!column) return undefined;
  return {
    bookId: Math.floor(column.hebRefId / 1_000_000),
    chapter: Math.floor(column.hebRefId / 1000) % 1000,
  };
}

/**
 * Index of the word at an Elb1871 position among the shown words (ordered by `hebRefId`). In a revised verse that lost
 * the word: the next one that has a base; without any, the word at the same share of the verse.
 */
export function wordFinder(words: readonly BookWord[]) {
  const verses = new Map<number, { start: number; count: number }>();
  const order: number[] = [];
  words.forEach((word, index) => {
    const id = word.hebRefId ?? 0;
    const verse = verses.get(id);
    if (verse) verse.count++;
    else {
      verses.set(id, { start: index, count: 1 });
      order.push(id);
    }
  });
  return (hebRefId: number, position: number): number => {
    const verse = verses.get(hebRefId);
    if (!verse) {
      const next = order.find((id) => id > hebRefId);
      return next === undefined ? words.length : (verses.get(next)?.start ?? words.length);
    }
    if (position <= 1) return verse.start;
    let following: { index: number; position: number } | undefined;
    let highest = position;
    for (let index = verse.start; index < verse.start + verse.count; index++) {
      const base = words[index]?.position;
      if (base === undefined) continue;
      if (base === position) return index;
      highest = Math.max(highest, base);
      if (base > position && (!following || base < following.position)) {
        following = { index, position: base };
      }
    }
    if (following) return following.index;
    return verse.start + Math.floor(((position - 1) / highest) * verse.count);
  };
}

/** The window as word indexes: what `layoutColumns` lays out. */
export function placeColumns(
  window: EditionWindow,
  data: PrintColumns,
  linesPerColumn: number,
  words: readonly BookWord[],
): { pages: FixedPage[]; breaks: Map<number, number> } {
  const find = wordFinder(words);
  const indexOf = (key: number) => find(Math.floor(key / 1000), key % 1000);
  const keys = [...window.pages.flatMap((page) => page.keys), window.after];
  const starts = keys.map((key) => (key === undefined ? undefined : indexOf(key)));
  if (window.after === undefined) starts[starts.length - 1] = words.length;
  // a start taken out above: the text between its neighbours is shared evenly
  let known = 0;
  for (let i = 1; i < starts.length; i++) {
    const start = starts[i];
    if (start === undefined) continue;
    const from = starts[known] ?? 0;
    const to = Math.max(from, start);
    for (let j = known + 1; j <= i; j++) {
      starts[j] = from + Math.round(((to - from) * (j - known)) / (i - known));
    }
    known = i;
  }
  const short = new Map(data.lineCounts?.map((c) => [c.page, c.lineCount]));
  let at = 0;
  const pages = window.pages.map(({ keys: own, ...page }) => ({
    ...page,
    columns: own.map(() => {
      const column = {
        start: starts[at] ?? 0,
        end: starts[at + 1] ?? words.length,
        lines: short.get(page.number) ?? linesPerColumn,
      };
      at++;
      return column;
    }),
  }));
  const from = pages[0]?.columns[0]?.start ?? 0;
  const to = starts[starts.length - 1] ?? words.length;
  const breaks = new Map<number, number>();
  for (const paragraph of data.breaks ?? []) {
    const index = indexOf(keyOf(paragraph.hebRefId, paragraph.position));
    if (index >= from && index < to) breaks.set(index, paragraph.emptyLinesBefore ?? 0);
  }
  return { pages, breaks };
}
