/**
 * Line breaking and pagination of the book view (roadmap 0040). Pure: no React, no DOM. Every length is in em of the
 * text font, so which word stands on which line never depends on the size on screen.
 */

export interface BookWord {
  chapter: number;
  verse: number;
  text: string;
}

export interface BookGeometry {
  columns: 1 | 2;
  linesPerColumn: number;
  columnWidth: number;
  versePerLine: boolean;
}

export const DEFAULT_BOOK_GEOMETRY: BookGeometry = {
  columns: 2,
  linesPerColumn: 50,
  columnWidth: 19,
  versePerLine: false,
};

/** Fixed measures of a page in em; `index.css` (`.book-page`) uses the same values. */
export const PAGE_METRICS = {
  lineHeight: 1.25,
  margin: 2.9,
  columnGap: 2.9,
  top: 2.8,
  bottom: 1.7,
} as const;

/** Size of the chapter number relative to the text, and the space after it. */
export const CHAPTER_NUMBER_SCALE = 2.35;
const CHAPTER_NUMBER_SPACE = 0.35;
const CHAPTER_MIN_INDENT = 2.3;
const CHAPTER_LINES = 2;
const TITLE_LINES = 4;
/** Justifying widens a gap to at most this many spaces (its own and 3.2 more); above it the line stays ragged. */
export const MAX_GAP_SPACES = 4.2;

export function pageSize(geometry: BookGeometry): { width: number; height: number } {
  const { columns, columnWidth, linesPerColumn } = geometry;
  return {
    width: 2 * PAGE_METRICS.margin + columns * columnWidth + (columns - 1) * PAGE_METRICS.columnGap,
    height: PAGE_METRICS.top + linesPerColumn * PAGE_METRICS.lineHeight + PAGE_METRICS.bottom,
  };
}

/** Width of a text in em, in the regular or the semibold weight. */
export type MeasureText = (text: string, semibold?: boolean) => number;

export interface BookLayoutInput {
  /** Name of the Bible book, printed above its first line. */
  title: string;
  words: readonly BookWord[];
  geometry: BookGeometry;
  measure: MeasureText;
  /** Phase B (printed editions): word indexes that start a column. Not applied yet. */
  columnStarts?: readonly number[];
  /** Phase B: empty lines before a word index. Not applied yet. */
  paragraphs?: ReadonlyMap<number, number>;
}

/** A word of the line (`word` is its index in the input) or the asterisk between two verses (`word` null). */
export interface BookLineItem {
  word: number | null;
  text: string;
}

export interface BookTitleLine {
  kind: "title";
  text: string;
  /** In lines. */
  height: number;
}

export interface BookTextLine {
  kind: "text";
  height: number;
  /** Set on the first line of a chapter. */
  chapter?: number;
  /** Verses starting in this line: they share one entry in the margin. */
  verses: number[];
  indent: number;
  /** Added to every space of the line to justify it. */
  wordSpacing: number;
  items: BookLineItem[];
}

export type BookLine = BookTitleLine | BookTextLine;

export interface BookColumn {
  lines: BookLine[];
  /** Word indexes `start` (inclusive) to `end` (exclusive). */
  start: number;
  end: number;
}

export interface BookPageLayout {
  /** From 1 per Bible book; odd pages are left pages. */
  number: number;
  columns: BookColumn[];
}

interface OpenLine extends BookTextLine {
  width: number;
}

function breakLines({ title, words, geometry, measure }: BookLayoutInput): BookLine[] {
  const { columnWidth, versePerLine } = geometry;
  const space = measure(" ");
  const star = measure("*");
  const widths = new Map<string, number>();
  const widthOf = (text: string) => {
    let width = widths.get(text);
    if (width === undefined) {
      width = measure(text);
      widths.set(text, width);
    }
    return width;
  };

  const lines: BookLine[] =
    words.length > 0 ? [{ kind: "title", text: title, height: TITLE_LINES }] : [];
  let line: OpenLine | undefined;
  /** Indented lines still to come beside the chapter number, and their indent. */
  let indented = 0;
  let indent = 0;
  /** Lines of the chapter so far: a chapter of one line still needs the height of its number. */
  let chapterLines = 0;

  const open = () => {
    line = {
      kind: "text",
      height: 1,
      verses: [],
      indent: indented > 0 ? indent : 0,
      wordSpacing: 0,
      items: [],
      width: 0,
    };
    if (indented > 0) indented--;
  };
  const close = (lastOfParagraph: boolean) => {
    if (!line) return;
    const { width, ...done } = line;
    const gaps = done.items.length - 1;
    const free = columnWidth - done.indent - width;
    const extra = gaps > 0 ? free / gaps : 0;
    if (!lastOfParagraph && extra > 0 && space + extra <= MAX_GAP_SPACES * space) {
      done.wordSpacing = extra;
    }
    lines.push(done);
    chapterLines++;
    line = undefined;
  };
  const add = (item: BookLineItem, width: number) => {
    if (!line) return;
    line.width += (line.items.length > 0 ? space : 0) + width;
    line.items.push(item);
  };
  const fits = (width: number) =>
    !!line && line.width + space + width <= columnWidth - line.indent + 1e-9;

  words.forEach((word, index) => {
    const before = words[index - 1];
    const newChapter = before?.chapter !== word.chapter;
    const newVerse = newChapter || before?.verse !== word.verse;
    let asterisk = false;

    if (newChapter) {
      close(true);
      const last = lines[lines.length - 1];
      if (chapterLines === 1 && last) last.height = CHAPTER_LINES;
      chapterLines = 0;
      indented = CHAPTER_LINES;
      indent = Math.max(
        CHAPTER_MIN_INDENT,
        measure(String(word.chapter), true) * CHAPTER_NUMBER_SCALE + CHAPTER_NUMBER_SPACE,
      );
      open();
      if (line) line.chapter = word.chapter;
    } else if (newVerse && versePerLine) {
      close(true);
    } else if (newVerse) {
      // the asterisk stays at the end of the line; without room it starts the next one
      if (fits(star)) add({ word: null, text: "*" }, star);
      else asterisk = true;
    }

    const width = widthOf(word.text);
    if (line && line.items.length > 0 && (asterisk || !fits(width))) close(false);
    if (!line) open();
    if (asterisk) add({ word: null, text: "*" }, star);
    add({ word: index, text: word.text }, width);
    // verse 1 of a chapter is named by the chapter number
    if (newVerse && !(newChapter && word.verse === 1)) line?.verses.push(word.verse);
  });
  close(true);
  const last = lines[lines.length - 1];
  if (chapterLines === 1 && last) last.height = CHAPTER_LINES;
  return lines;
}

/** Free layout: the columns are filled line by line. A Bible book starts on a new left page (one book per call). */
export function layoutBook(input: BookLayoutInput): BookPageLayout[] {
  const { columns: perPage, linesPerColumn } = input.geometry;
  const columns: BookColumn[] = [];
  let lines: BookLine[] = [];
  let used = 0;
  let start = 0;
  let end = 0;
  const put = () => {
    if (lines.length === 0) return;
    columns.push({ lines, start, end });
    lines = [];
    used = 0;
    start = end;
  };
  for (const line of breakLines(input)) {
    // a chapter number needs two free lines
    const needed =
      line.kind === "text" && line.chapter !== undefined
        ? Math.max(CHAPTER_LINES, line.height)
        : line.height;
    if (used + needed > linesPerColumn) put();
    lines.push(line);
    used += line.height;
    if (line.kind === "text") {
      // the line may end with an asterisk
      const last = line.items.findLast((item) => item.word !== null)?.word;
      if (typeof last === "number") end = last + 1;
    }
  }
  put();

  const pages: BookPageLayout[] = [];
  for (let i = 0; i < columns.length; i += perPage) {
    pages.push({ number: pages.length + 1, columns: columns.slice(i, i + perPage) });
  }
  return pages;
}

/** Index of the page holding a word; the last page for an index past the end. */
export function pageOfWord(pages: readonly BookPageLayout[], word: number): number {
  const found = pages.findIndex((page) => word < (page.columns[page.columns.length - 1]?.end ?? 0));
  return found < 0 ? Math.max(0, pages.length - 1) : found;
}

/** The first verse beginning in words `start` to `end`, else the verse running over them: it names the address. */
export function activeWordIn(words: readonly BookWord[], start: number, end: number): number {
  for (let i = start; i < end; i++) {
    const before = words[i - 1];
    if (before?.chapter !== words[i]?.chapter || before?.verse !== words[i]?.verse) return i;
  }
  return start;
}

export function activeWordOfPage(words: readonly BookWord[], page: BookPageLayout): number {
  const start = page.columns[0]?.start ?? 0;
  return activeWordIn(words, start, page.columns[page.columns.length - 1]?.end ?? start);
}
