/**
 * Line breaking and pagination of the book view (roadmap 0040). Pure: no React, no DOM. Every length is in em of the
 * text font, so which word stands on which line never depends on the size on screen.
 */

import { chapterId, chaptersOf } from "./chapterRanges";
import type { Hyphenate } from "./hyphenation";
import { separatorAfter } from "./words";

export interface BookWord {
  chapter: number;
  verse: number;
  text: string;
  /** Bible book, Elb1871 verse (`HebRefId`) and position in it: where printed editions record their columns. */
  book?: number;
  hebRefId?: number;
  /** Absent for a word of a revision that has no base in Elb1871. */
  position?: number;
}

export interface BookGeometry {
  columns: 1 | 2;
  linesPerColumn: number;
  columnWidth: number;
  versePerLine: boolean;
  /** Chapters in which every verse starts a new line although `versePerLine` is off (`chapterRanges`). */
  versePerLineChapters: string;
  /** Chapter numbers stand in the margin instead of over two lines of the text. */
  chapterInMargin: boolean;
  /** The first line of a paragraph is indented; only printed editions have paragraphs. */
  indentParagraphs: boolean;
}

export const DEFAULT_BOOK_GEOMETRY: BookGeometry = {
  columns: 2,
  linesPerColumn: 50,
  columnWidth: 19,
  versePerLine: false,
  versePerLineChapters: "",
  chapterInMargin: false,
  indentParagraphs: false,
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
/** Indent of the first line of a paragraph, in em. */
export const PARAGRAPH_INDENT = 1;
/** Justifying widens a gap to at most this many spaces (its own and 3.2 more); above it the line stays ragged. */
export const MAX_GAP_SPACES = 4.2;
/** A word is broken only where the line would otherwise get gaps wider than this many spaces, or stay ragged. */
export const HYPHENATE_FROM_SPACES = 2.5;
/** Lines in a row that may end with a hyphen. */
export const MAX_HYPHENS = 3;
/** Original text: numbers of verses beginning in one line; more (verses without text) do not fit into the margin. */
export const MAX_LINE_VERSES = 2;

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
  /** Absent: no word is broken. */
  hyphenate?: Hyphenate;
}

/**
 * How the original text is set (roadmap 0042). Its lines are broken in em of their own size, but counted in lines of the
 * German page (`BookLine.height`), so that everything placed by lines stays right.
 */
export interface BookScript {
  lang: "he" | "grc";
  /** Size relative to the German text. */
  size: number;
  /** In em of its own size. */
  lineHeight: number;
}

/** The verse an original word belongs to, as the page knows it: by the German words of the laid out book. */
export interface OriginalVerseRef {
  verse: number;
  /** German word indexes `start` (inclusive) to `end` (exclusive). */
  start: number;
  end: number;
  /** The verse has no original text: a dash stands for it. */
  missing?: boolean;
  /** Its text is that of the LXX. */
  lxx?: true;
}

/** A word of the line (`word` is its index in the input) or the asterisk between two verses (`word` null). */
export interface BookLineItem {
  word: number | null;
  text: string;
  /** Set for a word broken over two lines of a column: its beginning with the hyphen, or its rest. */
  part?: "start" | "end";
  /** Written together with the item before it, without a space (after a maqaf). */
  glued?: true;
  /** Original text only: `word` then counts the original words, and this leads back to the German ones. */
  verse?: OriginalVerseRef;
  /** Id of the original word (of an LXX word with `verse.lxx`). */
  id?: number;
  /** A Greek word that is not in all main editions. */
  partial?: true;
  /** Belongs to an addition of the LXX: one of its words, or the reference before them. */
  addition?: "word" | "label";
}

export interface BookTitleLine {
  kind: "title";
  text: string;
  /** In lines. */
  height: number;
  /** At the top of a page with two columns: it stands over both, the second one begins below it. */
  wide?: boolean;
}

/** Empty lines before a paragraph of a printed edition, or beside a title over both columns. */
export interface BookSpaceLine {
  kind: "space";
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
  /** Absent: German text. */
  script?: BookScript;
}

export type BookLine = BookTitleLine | BookSpaceLine | BookTextLine;

export interface BookColumn {
  lines: BookLine[];
  /** Word indexes `start` (inclusive) to `end` (exclusive). */
  start: number;
  end: number;
  /** Letter spacing in em (negative) with which a printed column was made to fit; absent: normal. */
  tracking?: number;
  /** Lines of a printed column below its text area: it did not fit even at the tightest spacing. */
  overflow?: number;
}

export interface BookPageLayout {
  /** From 1 per Bible book in the free layout, else the printed page number. */
  number: number;
  /** Set for printed editions; else odd pages are left pages (`pageSide`). */
  side?: "left" | "right";
  /** Printed editions: true if the place of any column of the page is computed, false if all are recorded. */
  estimated?: boolean;
  columns: BookColumn[];
}

interface OpenLine extends BookTextLine {
  width: number;
  /** Spaces that are widened to justify the line. */
  gaps: number;
}

export const pageSide = (page: Pick<BookPageLayout, "number" | "side">): "left" | "right" =>
  page.side ?? (page.number % 2 === 1 ? "left" : "right");

/** Measured widths, one measurement per distinct text. */
export function measurer(measure: MeasureText) {
  const widths = new Map<string, number>();
  return (text: string) => {
    let width = widths.get(text);
    if (width === undefined) {
      width = measure(text);
      widths.set(text, width);
    }
    return width;
  };
}

/** Whether the verses of a word's chapter each start a new line. */
export function verseLines({ versePerLine, versePerLineChapters }: BookGeometry) {
  const chapters = chaptersOf(versePerLineChapters);
  return (word: BookWord | undefined) =>
    versePerLine || (!!word && chapters.has(chapterId(word.book ?? 0, word.chapter)));
}

/** Lines that must be free in a column for a line: a chapter number in the text takes two. */
const neededLines = (line: BookLine, { chapterInMargin }: BookGeometry) =>
  line.kind === "text" && line.chapter !== undefined && !chapterInMargin
    ? Math.max(CHAPTER_LINES, line.height)
    : line.height;

export interface Segment {
  words: readonly BookWord[];
  /** Word indexes `from` (inclusive) to `to` (exclusive). */
  from: number;
  to: number;
  /** Name of a Bible book by the index of its first word. */
  titles: ReadonlyMap<number, string>;
  geometry: BookGeometry;
  ownLines: ReturnType<typeof verseLines>;
  measure: MeasureText;
  widthOf: (text: string) => number;
  /** Letter spacing in em, added to every character. */
  tracking: number;
  /** Empty lines before a word index that starts a paragraph. */
  breaks?: ReadonlyMap<number, number>;
  hyphenate?: Hyphenate;
  /** Free layout: the lines run on into the next column after this many; a word is never broken over that border. */
  linesPerColumn?: number;
  /** The asterisk before the first word found no room before `from`. */
  star?: boolean;
  /** Word index whose title stands over both columns. */
  wideTitle?: number;
  /** Original text; its words are measured in its own font. Absent: German. */
  script?: BookScript;
}

/** The words `from` to `to` as lines; `star`: the asterisk before the word `to` still has to be set. */
export function breakLines(segment: Segment): { lines: BookLine[]; star: boolean } {
  const { words, from, to, titles, geometry, ownLines, measure, widthOf, tracking, breaks } =
    segment;
  const { hyphenate, linesPerColumn = Number.POSITIVE_INFINITY, script } = segment;
  const { chapterInMargin, indentParagraphs } = geometry;
  const columnWidth = geometry.columnWidth / (script?.size ?? 1);
  /** Height of a text line in lines of the page. */
  const lineUnit = script ? (script.size * script.lineHeight) / PAGE_METRICS.lineHeight : 1;
  const space = widthOf(" ") + tracking;
  const star = widthOf("*") + tracking;

  const lines: BookLine[] = [];
  let line: OpenLine | undefined;
  /** Indented lines still to come beside the chapter number, and their indent. */
  let indented = 0;
  let indent = 0;
  /** The next line starts a paragraph. */
  let paragraph = false;
  /** Lines of the chapter so far: a chapter of one line still needs the height of its number. */
  let chapterLines = 0;
  /** Lines before the current one that end with a hyphen, without a line between them. */
  let hyphens = 0;
  /** Lines used in the current column. */
  let used = 0;
  /** Lines the next column begins with: those of a title over both. */
  let reserved = 0;

  const moves = (next: BookLine) => used + neededLines(next, geometry) > linesPerColumn;
  const startOf = (next: BookLine) => (moves(next) ? reserved : used);
  const put = (next: BookLine) => {
    const moved = moves(next);
    used = startOf(next) + next.height;
    if (moved) reserved = 0;
    if (next.kind === "title" && next.wide) reserved = used;
    lines.push(next);
  };
  const open = () => {
    line = {
      kind: "text",
      height: lineUnit,
      verses: [],
      indent: (indented > 0 ? indent : 0) + (paragraph ? PARAGRAPH_INDENT : 0),
      wordSpacing: 0,
      items: [],
      ...(script && { script }),
      width: 0,
      gaps: 0,
    };
    if (indented > 0) indented--;
    paragraph = false;
  };
  const close = (lastOfParagraph: boolean) => {
    if (!line) return;
    const { width, gaps, ...done } = line;
    const free = columnWidth - done.indent - width;
    const extra = gaps > 0 ? free / gaps : 0;
    if (!lastOfParagraph && extra > 0 && space + extra <= MAX_GAP_SPACES * space) {
      done.wordSpacing = extra;
    }
    put(done);
    hyphens = done.items.at(-1)?.part === "start" ? hyphens + 1 : 0;
    chapterLines++;
    line = undefined;
  };
  const add = (item: BookLineItem, width: number) => {
    if (!line) return;
    const glued = isGlued();
    if (line.items.length > 0 && !glued) {
      line.width += space;
      line.gaps++;
    }
    // some Hebrew words hold a space (before a paseq or a paragraph sign), which is widened as well
    if (script) line.gaps += item.text.split(" ").length - 1;
    line.width += width;
    line.items.push(glued ? { ...item, glued } : item);
  };
  /** The next item follows a maqaf: no space between them. */
  const isGlued = () => {
    const before = script && line?.items.at(-1);
    return !!before && separatorAfter(before.text) === "";
  };
  const fits = (width: number) =>
    !!line && line.width + (isGlued() ? 0 : space) + width <= columnWidth - line.indent + 1e-9;
  /** The longest beginning of a word that fits into the line, if the line needs it and goes on in this column. */
  const split = (text: string) => {
    if (!hyphenate || !line || hyphens >= MAX_HYPHENS || startOf(line) + 1 >= linesPerColumn)
      return undefined;
    const gaps = line.items.length - 1;
    const free = columnWidth - line.indent - line.width;
    if (gaps > 0 && space + free / gaps <= HYPHENATE_FROM_SPACES * space) return undefined;
    for (const at of hyphenate(text).toReversed()) {
      const head = text[at - 1] === "-" ? text.slice(0, at) : `${text.slice(0, at)}-`;
      const width = widthOf(head) + tracking * head.length;
      if (fits(width)) return { head, width, rest: text.slice(at) };
    }
    return undefined;
  };
  const endChapter = () => {
    if (chapterInMargin) return;
    const last = lines[lines.length - 1];
    if (chapterLines === 1 && last?.kind === "text" && last.chapter !== undefined) {
      last.height = CHAPTER_LINES * lineUnit;
      used += CHAPTER_LINES - 1;
    }
  };
  const startsChapter = (index: number) => {
    const before = words[index - 1];
    return before?.chapter !== words[index]?.chapter || before?.book !== words[index]?.book;
  };
  const startsVerse = (index: number) =>
    startsChapter(index) || words[index - 1]?.verse !== words[index]?.verse;

  for (let index = from; index < to; index++) {
    const word = words[index] as BookWord;
    const newChapter = startsChapter(index);
    const newVerse = startsVerse(index);
    const gap = breaks?.get(index);
    let asterisk = index === from && !!segment.star;

    if (newChapter) {
      close(true);
      endChapter();
    } else if (newVerse && ownLines(word)) {
      close(true);
    } else if (newVerse && index > from) {
      // the asterisk stays at the end of the line; without room it starts the next one
      if (fits(star)) add({ word: null, text: "*" }, star);
      else asterisk = true;
    }
    if (gap !== undefined) {
      close(true);
      if (gap > 0) put({ kind: "space", height: gap });
      // a new line parts the verses already
      asterisk = false;
      paragraph = indentParagraphs;
    }
    const title = titles.get(index);
    if (title !== undefined) {
      const wide = index === segment.wideTitle;
      put({ kind: "title", text: title, height: TITLE_LINES, ...(wide && { wide }) });
    }
    if (newChapter) {
      chapterLines = 0;
      indented = chapterInMargin ? 0 : CHAPTER_LINES;
      indent = Math.max(
        CHAPTER_MIN_INDENT,
        measure(String(word.chapter), true) * CHAPTER_NUMBER_SCALE + CHAPTER_NUMBER_SPACE,
      );
      open();
      if (line) line.chapter = word.chapter;
    }

    // verse 1 of a chapter is named by the chapter number
    const named = newVerse && !(newChapter && word.verse === 1);
    const width = widthOf(word.text) + tracking * word.text.length;
    const crowded = !!script && named && (line?.verses.length ?? 0) >= MAX_LINE_VERSES;
    if (line && line.items.length > 0 && (asterisk || crowded || !fits(width))) {
      const broken = asterisk || crowded ? undefined : split(word.text);
      if (broken) {
        add({ word: index, text: broken.head, part: "start" }, broken.width);
        if (named) line.verses.push(word.verse);
        close(false);
        open();
        const rest = widthOf(broken.rest) + tracking * broken.rest.length;
        add({ word: index, text: broken.rest, part: "end" }, rest);
        continue;
      }
      close(crowded);
    }
    if (!line) open();
    if (asterisk) add({ word: null, text: "*" }, star);
    add({ word: index, text: word.text }, width);
    if (named) line?.verses.push(word.verse);
  }

  // where the segment ends inside the text: does the paragraph go on?
  const next = words[to];
  const newVerse = !!next && !startsChapter(to) && startsVerse(to);
  let pending = false;
  const newLine = newVerse && ownLines(next);
  if (newVerse && !newLine) {
    if (fits(star)) add({ word: null, text: "*" }, star);
    else pending = true;
  }
  close(!next || startsChapter(to) || newLine || !!breaks?.has(to));
  endChapter();
  return { lines, star: pending };
}

/** Free layout: the columns are filled line by line. A Bible book starts on a new left page (one book per call). */
export function layoutBook(input: BookLayoutInput): BookPageLayout[] {
  const { title, words, geometry, measure, hyphenate } = input;
  const { columns: perPage, linesPerColumn } = geometry;
  const { lines: all } = breakLines({
    words,
    from: 0,
    to: words.length,
    titles: new Map([[0, title]]),
    geometry,
    ownLines: verseLines(geometry),
    measure,
    widthOf: measurer(measure),
    tracking: 0,
    hyphenate,
    linesPerColumn,
    wideTitle: perPage === 2 ? 0 : undefined,
  });
  const columns: BookColumn[] = [];
  let lines: BookLine[] = [];
  let used = 0;
  let start = 0;
  let end = 0;
  const put = () => {
    if (lines.length === 0) return;
    columns.push({ lines, start, end });
    // beside a title over both columns the second one stays empty
    const beside = columns.length === 1 && perPage === 2 ? titleLines(columns[0]) : 0;
    lines = beside > 0 ? [{ kind: "space", height: beside }] : [];
    used = beside;
    start = end;
  };
  for (const line of all) {
    if (used + neededLines(line, geometry) > linesPerColumn) put();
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

/** Steps and limit of the tighter letter spacing of a printed column, in em. */
export const TRACKING_STEP = 0.004;
/** `steps` of them as a letter spacing; rounded, as it is written to CSS. */
const trackingOf = (steps: number) =>
  steps === 0 ? 0 : -Math.round(steps * TRACKING_STEP * 1000) / 1000;
const TRACKING_STEPS = 9;

export const usedLines = (lines: readonly BookLine[]) =>
  lines.reduce((sum, line) => sum + line.height, 0);

/** Lines at the top of a column up to the end of the title it begins with; 0 without one. */
export function titleLines(column: BookColumn | undefined): number {
  const lines = column?.lines ?? [];
  const title = lines.findIndex((line) => line.kind !== "space");
  return lines[title]?.kind === "title" ? usedLines(lines.slice(0, title + 1)) : 0;
}

export interface FixedColumn {
  /** Word indexes `start` (inclusive) to `end` (exclusive). */
  start: number;
  end: number;
  /** Lines the printed column has. */
  lines: number;
}

export interface FixedPage {
  number: number;
  side: "left" | "right";
  estimated: boolean;
  columns: readonly FixedColumn[];
}

export interface FixedLayoutInput {
  words: readonly BookWord[];
  /** Name of a Bible book by the index of its first word. */
  titles: ReadonlyMap<number, string>;
  geometry: BookGeometry;
  measure: MeasureText;
  /** Absent: no word is broken. */
  hyphenate?: Hyphenate;
  breaks: ReadonlyMap<number, number>;
  pages: readonly FixedPage[];
}

/**
 * Printed edition: every column holds exactly its words. One that is too long for its lines is set tighter, step by step;
 * if that is not enough, the extra lines stay below the text area (docs/roadmaps/0040-book-view/04, "Fitting a column").
 */
export function layoutColumns(input: FixedLayoutInput): BookPageLayout[] {
  const { words, titles, geometry, measure, hyphenate, breaks } = input;
  const widthOf = measurer(measure);
  const ownLines = verseLines(geometry);
  let star = false;
  return input.pages.map(({ columns, ...page }) => {
    const wideTitle = columns.length === 2 ? columns[0]?.start : undefined;
    /** Lines of the title over both columns. */
    let beside = 0;
    const laid = columns.map(({ start, end, lines: capacity }, index) => {
      let step = 0;
      let broken: ReturnType<typeof breakLines>;
      let over: number;
      do {
        broken = breakLines({
          words,
          from: start,
          to: end,
          titles,
          geometry,
          ownLines,
          measure,
          widthOf,
          tracking: trackingOf(step),
          hyphenate,
          breaks,
          star,
          wideTitle: index === 0 ? wideTitle : undefined,
        });
        if (beside > 0 && end > start) broken.lines.unshift({ kind: "space", height: beside });
        over = usedLines(broken.lines) - capacity;
      } while (over > 0 && step++ < TRACKING_STEPS);
      // an empty column passes the asterisk on
      if (end > start) star = broken.star;
      const column: BookColumn = { lines: broken.lines, start, end };
      const tracking = Math.min(step, TRACKING_STEPS);
      if (tracking > 0) column.tracking = trackingOf(tracking);
      if (over > 0) column.overflow = over;
      if (index === 0 && wideTitle !== undefined) beside = titleLines(column);
      return column;
    });
    return { ...page, columns: laid };
  });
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
