/**
 * Which part of the open book the book view shows and how turning moves through it (roadmap 0040). Pure: no React, no
 * DOM. The line breaking (`bookLayout.ts`) does not depend on any of this.
 */
import {
  type BookGeometry,
  type BookLineItem,
  type BookPageLayout,
  PAGE_METRICS,
  pageSide,
  pageSize,
} from "./bookLayout";

/** Two pages beside each other, one page with the edge of its neighbour, or one column. */
export type BookStage = "two" | "page" | "column";

/** The smallest readable size in px unless the reader sets another one; a part that is then too high scrolls. */
export const MIN_BOOK_FONT = 12;
/** A part that has to scroll is not enlarged beyond this size (or beyond a larger smallest size). */
const SCROLL_MAX_FONT = 16;
/** Visible of the neighbouring page and of the neighbouring column, in em. */
const PAGE_PEEK = 1.6;
const COLUMN_PEEK = 1.7;

/** `width` and `height` are those of the centre area in px. */
export function pickBookStage(
  width: number,
  height: number,
  geometry: BookGeometry,
  minFont = MIN_BOOK_FONT,
  maxPages: 1 | 2 = 2,
): BookStage {
  const page = pageSize(geometry);
  const both = width / (2 * page.width) >= minFont && height / page.height >= minFont;
  if (maxPages === 2 && both) return "two";
  return width / (page.width + PAGE_PEEK) >= minFont ? "page" : "column";
}

/** Width the stage needs, in em. A single column per page has no neighbour within reach: the gutter is too wide. */
function stageWidth(geometry: BookGeometry, stage: BookStage): number {
  const page = pageSize(geometry).width;
  if (stage === "two") return 2 * page;
  if (stage === "page") return page + PAGE_PEEK;
  const { margin, columnGap } = PAGE_METRICS;
  const column = margin + geometry.columnWidth;
  return geometry.columns === 2 ? column + columnGap + COLUMN_PEEK : column + COLUMN_PEEK;
}

/**
 * Width in px of the visible window, centred in the area. Of the neighbour of one page or column only the edge is seen,
 * so a wider area (the font is capped by the height) shows no more of it.
 */
export function bookWindow(
  stage: BookStage,
  geometry: BookGeometry,
  width: number,
  fontSize: number,
): number {
  return stage === "two" ? width : Math.min(width, stageWidth(geometry, stage) * fontSize);
}

/** Font size in px at which the stage fills the area. */
export function bookFontSize(
  width: number,
  height: number,
  geometry: BookGeometry,
  stage: BookStage,
  minFont = MIN_BOOK_FONT,
): number {
  const byWidth = width / stageWidth(geometry, stage);
  const byHeight = height / pageSize(geometry).height;
  return Math.min(byWidth, byHeight >= minFont ? byHeight : Math.max(SCROLL_MAX_FONT, minFont));
}

/** Indexes of a page and of one of its columns. */
export interface BookPosition {
  page: number;
  column: number;
}

export function positionOfWord(pages: readonly BookPageLayout[], word: number): BookPosition {
  for (let page = 0; page < pages.length; page++) {
    const column = pages[page]?.columns.findIndex((c) => word < c.end) ?? -1;
    if (column >= 0) return { page, column };
  }
  return lastPosition(pages);
}

export function lastPosition(pages: readonly BookPageLayout[]): BookPosition {
  const page = Math.max(0, pages.length - 1);
  return { page, column: Math.max(0, (pages[page]?.columns.length ?? 1) - 1) };
}

/** 1 if the first page is a right one (a printed edition may begin so), else 0. */
export const spreadShift = (pages: readonly BookPageLayout[]): 0 | 1 =>
  pages[0] && pageSide(pages[0]) === "right" ? 1 : 0;

/** The left page of the open book, as an index; -1 if the first page is a right one and stands alone. */
export const spreadStart = (page: number, shift = 0) => page - ((page + shift) % 2);

/** A column of a printed edition may hold no word: turning passes over it. */
const holdsWords = (pages: readonly BookPageLayout[], page: number, column?: number) => {
  const columns = pages[page]?.columns ?? [];
  const some = column === undefined ? columns : columns.slice(column, column + 1);
  return some.some((c) => c.end > c.start);
};

/** The part before or after; null when turning leaves the laid out pages. */
export function stepBook(
  pages: readonly BookPageLayout[],
  position: BookPosition,
  stage: BookStage,
  step: -1 | 1,
): BookPosition | null {
  if (stage === "column") {
    let { page, column } = position;
    for (;;) {
      column += step;
      if (column < 0 || column >= (pages[page]?.columns.length ?? 0)) {
        page += step;
        const next = pages[page];
        if (!next) return null;
        column = step < 0 ? next.columns.length - 1 : 0;
      }
      if (holdsWords(pages, page, column)) return { page, column };
    }
  }
  const shift = spreadShift(pages);
  const size = stage === "two" ? 2 : 1;
  let page = stage === "two" ? spreadStart(position.page, shift) : position.page;
  for (;;) {
    page += size * step;
    if (page + size - 1 < 0 || page >= pages.length) return null;
    if (holdsWords(pages, page) || (size === 2 && holdsWords(pages, page + 1))) {
      return { page: Math.max(0, page), column: 0 };
    }
  }
}

/** Word indexes `start` (inclusive) to `end` (exclusive) of the part shown at a position. */
export function visibleWords(
  pages: readonly BookPageLayout[],
  position: BookPosition,
  stage: BookStage,
): { start: number; end: number } {
  const left = stage === "two" ? spreadStart(position.page, spreadShift(pages)) : position.page;
  const from = Math.max(0, left);
  const to = stage === "two" && pages[left + 1] ? left + 1 : from;
  const first = pages[from]?.columns;
  const last = pages[to]?.columns;
  const column = stage === "column" ? position.column : undefined;
  return {
    start: first?.[column ?? 0]?.start ?? 0,
    end: last?.[column ?? last.length - 1]?.end ?? 0,
  };
}

/**
 * How far the open book (left and right page without a gap) is moved, in px from the left edge of the area: a left page
 * or column is aligned to its outer margin, a right one the other way round.
 */
export function bookOffset(
  stage: BookStage,
  position: BookPosition,
  geometry: BookGeometry,
  width: number,
  fontSize: number,
  shift = 0,
): number {
  const page = pageSize(geometry).width * fontSize;
  const onRight = (position.page + shift) % 2 === 1;
  if (stage === "two") return (width - 2 * page) / 2;
  if (stage === "page") return onRight ? width - 2 * page : 0;
  const { margin, columnGap } = PAGE_METRICS;
  const { columnWidth } = geometry;
  const sheet = onRight ? page : 0;
  const column = sheet + (margin + position.column * (columnWidth + columnGap)) * fontSize;
  return alignsRight(stage, position, geometry, shift)
    ? width - column - (columnWidth + margin) * fontSize
    : margin * fontSize - column;
}

/**
 * Whether the outer edge of the shown part is its right one. Two pages begin at the left; one page or column shows its
 * neighbour's edge on the inner side.
 */
export function alignsRight(
  stage: BookStage,
  position: BookPosition,
  geometry: BookGeometry,
  shift = 0,
): boolean {
  const onRight = (position.page + shift) % 2 === 1;
  if (stage === "two") return false;
  if (stage === "page") return onRight;
  return geometry.columns === 2 ? position.column !== 0 : onRight;
}

/**
 * The place of a word in the text of its line (the items joined by spaces), to find it on the screen. `word` is always a
 * German word; in the original text the first word of its verse in the column stands for it.
 */
export function wordSpan(
  pages: readonly BookPageLayout[],
  position: BookPosition,
  word: number,
): { row: number; from: number; length: number } | undefined {
  const lines = pages[position.page]?.columns[position.column]?.lines ?? [];
  for (const [row, line] of lines.entries()) {
    if (line.kind !== "text") continue;
    let from = 0;
    for (const item of line.items) {
      if (from > 0 && !item.glued) from++;
      const found = item.verse
        ? word >= item.verse.start && word < item.verse.end
        : item.word === word;
      if (found) return { row, from, length: item.text.length };
      from += item.text.length;
    }
  }
}

/** Distance in em from the top of the page to the line holding a word; in the original text to its verse. */
export function lineTop(
  pages: readonly BookPageLayout[],
  position: BookPosition,
  word: number,
): number {
  let lines = 0;
  for (const line of pages[position.page]?.columns[position.column]?.lines ?? []) {
    const reached = (item: BookLineItem) =>
      item.verse ? item.verse.end > word : (item.word ?? -1) >= word;
    if (line.kind === "text" && line.items.some(reached)) break;
    lines += line.height;
  }
  return PAGE_METRICS.top + lines * PAGE_METRICS.lineHeight;
}
