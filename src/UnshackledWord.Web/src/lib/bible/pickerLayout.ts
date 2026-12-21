import type { BibleStructureBook } from "./types";

/** Chapters per row in the picker, for every book. */
export const CHAPTERS_PER_ROW = 10;
/** Columns of the book lists: Old Testament 3 (13 books each), New Testament 2 (14 and 13). */
export const OT_COLUMNS = 3;
export const NT_COLUMNS = 2;

/** Splits a list into `columns` runs that are read top to bottom; the first runs take the extra items. */
export function splitIntoColumns<T>(items: readonly T[], columns: number): T[][] {
  const base = Math.floor(items.length / columns);
  const extra = items.length % columns;
  const result: T[][] = [];
  let start = 0;
  for (let column = 0; column < columns; column++) {
    const size = base + (column < extra ? 1 : 0);
    result.push(items.slice(start, start + size));
    start += size;
  }
  return result;
}

export interface PickerColumns {
  ot: BibleStructureBook[][];
  nt: BibleStructureBook[][];
}

/** Books of each testament in canonical order, filled column after column from the top. */
export function buildPickerColumns(books: readonly BibleStructureBook[]): PickerColumns {
  const sorted = [...books].sort((a, b) => a.id - b.id);
  return {
    ot: splitIntoColumns(
      sorted.filter((book) => book.testament === "ot"),
      OT_COLUMNS,
    ),
    nt: splitIntoColumns(
      sorted.filter((book) => book.testament === "nt"),
      NT_COLUMNS,
    ),
  };
}

/** A focusable place in the picker: a book button or a chapter link. */
export type PickerSlot = { area: "book"; id: number } | { area: "chapter"; chapter: number };

export type ArrowKey = "ArrowUp" | "ArrowDown" | "ArrowLeft" | "ArrowRight";

export function isArrowKey(key: string): key is ArrowKey {
  return key === "ArrowUp" || key === "ArrowDown" || key === "ArrowLeft" || key === "ArrowRight";
}

/**
 * Where an arrow key leads, following the visual order: down and up run along a book column and
 * continue in the next or previous column, right and left jump to the same row of the neighbouring
 * column. The last column leads on to the chapters of the chosen book, which in turn lead back to it.
 * Null where nothing lies in that direction.
 */
export function moveInPicker(
  from: PickerSlot,
  key: ArrowKey,
  columns: readonly (readonly number[])[],
  chosenBookId: number | undefined,
  chapterCount: number,
): PickerSlot | null {
  if (from.area === "chapter") {
    const book: PickerSlot | null =
      chosenBookId === undefined ? null : { area: "book", id: chosenBookId };
    const chapter = (n: number): PickerSlot => ({ area: "chapter", chapter: n });
    const n = from.chapter;
    switch (key) {
      case "ArrowRight":
        return n < chapterCount ? chapter(n + 1) : null;
      case "ArrowLeft":
        return n > 1 ? chapter(n - 1) : book;
      case "ArrowDown": {
        if (n + CHAPTERS_PER_ROW <= chapterCount) return chapter(n + CHAPTERS_PER_ROW);
        const lastRow = Math.floor((chapterCount - 1) / CHAPTERS_PER_ROW);
        return Math.floor((n - 1) / CHAPTERS_PER_ROW) < lastRow ? chapter(chapterCount) : null;
      }
      case "ArrowUp":
        return n > CHAPTERS_PER_ROW ? chapter(n - CHAPTERS_PER_ROW) : book;
    }
  }
  const idsOf = (c: number): readonly number[] => columns[c] ?? [];
  const column = columns.findIndex((ids) => ids.includes(from.id));
  if (column < 0) return null;
  const row = idsOf(column).indexOf(from.id);
  const book = (c: number, r: number): PickerSlot | null => {
    const ids = idsOf(c);
    const id = ids[Math.min(r, ids.length - 1)];
    return id === undefined ? null : { area: "book", id };
  };
  const firstChapter: PickerSlot | null = chapterCount > 0 ? { area: "chapter", chapter: 1 } : null;
  switch (key) {
    case "ArrowDown":
      if (row + 1 < idsOf(column).length) return book(column, row + 1);
      return column + 1 < columns.length ? book(column + 1, 0) : firstChapter;
    case "ArrowUp":
      if (row > 0) return book(column, row - 1);
      return column > 0 ? book(column - 1, idsOf(column - 1).length - 1) : null;
    case "ArrowRight":
      return column + 1 < columns.length ? book(column + 1, row) : firstChapter;
    case "ArrowLeft":
      return column > 0 ? book(column - 1, row) : null;
  }
}
