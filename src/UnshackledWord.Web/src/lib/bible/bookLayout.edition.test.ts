import { describe, expect, it } from "vitest";
import {
  type BookGeometry,
  type BookPageLayout,
  type BookWord,
  type FixedPage,
  layoutColumns,
  TRACKING_STEP,
  usedLines,
} from "./bookLayout";
import { type BookPosition, spreadShift, spreadStart, stepBook, visibleWords } from "./bookStage";

/** Every letter and the space half an em. */
const measure = (text: string) => text.length * 0.5;
/** 16 em: with words of three letters eight fit into a line (15.5 em). */
const geometry: BookGeometry = {
  columns: 1,
  linesPerColumn: 30,
  columnWidth: 16,
  versePerLine: false,
};
const verse = (book: number, chapter: number, n: number, count: number): BookWord[] =>
  Array.from({ length: count }, () => ({ book, chapter, verse: n, text: "abc" }));

const page = (number: number, ...columns: [number, number, number][]): FixedPage => ({
  number,
  side: number % 2 === 0 ? "left" : "right",
  estimated: false,
  columns: columns.map(([start, end, lines]) => ({ start, end, lines })),
});

const lay = (words: BookWord[], pages: FixedPage[], breaks: [number, number][] = []) =>
  layoutColumns({
    words,
    titles: new Map(
      words.flatMap((w, i) => (words[i - 1]?.book !== w.book ? [[i, `Buch ${w.book}`]] : [])),
    ),
    geometry,
    measure,
    breaks: new Map(breaks),
    pages,
  });

const column = (pages: BookPageLayout[], at = 0, c = 0) =>
  pages[at]?.columns[c] as BookPageLayout["columns"][number];
const described = (pages: BookPageLayout[], at = 0) =>
  column(pages, at).lines.map((line) => {
    if (line.kind === "title") return line.text;
    if (line.kind === "space") return `(${line.height} leer)`;
    return `${line.chapter ?? ""}|${line.items.map((i) => (i.word === null ? "*" : i.word)).join(" ")}`;
  });
const placed = (pages: BookPageLayout[]) =>
  pages.flatMap((p) =>
    p.columns.flatMap((c) =>
      c.lines.flatMap((l) =>
        l.kind === "text" ? l.items.flatMap((i) => (i.word === null ? [] : [i.word])) : [],
      ),
    ),
  );
const range = (from: number, to: number) => Array.from({ length: to - from }, (_, i) => from + i);

describe("layoutColumns", () => {
  it("keeps every word in its column and never tightens a column that fits", () => {
    const words = verse(1, 1, 1, 60);
    const pages = lay(words, [page(2, [0, 25, 30]), page(3, [25, 60, 30])]);
    expect(placed(pages)).toEqual(range(0, 60));
    expect([column(pages).start, column(pages).end]).toEqual([0, 25]);
    expect(column(pages).tracking).toBeUndefined();
    expect(column(pages).overflow).toBeUndefined();
    expect(pages.map((p) => [p.number, p.side, p.estimated])).toEqual([
      [2, "left", false],
      [3, "right", false],
    ]);
  });

  it("tightens a column by steps until it fits, and counts the lines that still do not", () => {
    // 18 words do not fit into the 2 lines that the title leaves, however tight
    const words = verse(1, 2, 2, 18);
    const fixed = lay(words, [page(2, [0, 18, 6])]);
    // title 4 lines, the chapter number indents two lines
    const tight = column(fixed);
    expect(tight.overflow).toBeGreaterThan(0);
    expect(tight.tracking).toBeCloseTo(-9 * TRACKING_STEP);
    expect(tight.overflow).toBe(usedLines(tight.lines) - 6);
    expect(placed(fixed)).toEqual(range(0, 18));

    // without chapter and title: 9 words of 17.5 em would need -0.043 em per character, 33 words stay 5 lines
    const middle = [...verse(1, 1, 1, 1), ...verse(1, 1, 1, 64)];
    const fit = lay(middle, [page(2, [1, 1 + 33, 4])]);
    const column33 = column(fit);
    // the tightest setting is not enough either: it is kept, with the fifth line below
    expect(column33.tracking).toBeCloseTo(-9 * TRACKING_STEP);
    expect(column33.overflow).toBe(1);
  });

  it("uses the first step that fits", () => {
    // words of 10 letters: three and two spaces are 16 em, the width of the column
    const words = [
      ...verse(1, 1, 1, 1),
      ...[1, 2, 3].map(() => ({ book: 1, chapter: 1, verse: 1, text: "abcdefghij" })),
    ];
    const pages = lay(words, [page(2, [1, 4, 1])]);
    const c = column(pages);
    expect(c.tracking).toBeUndefined();
    const wider = [...words.slice(0, 3), { ...words[3], text: "abcdefghijk" } as BookWord];
    const tightened = column(lay(wider, [page(2, [1, 4, 1])]));
    // 33 characters are 16.5 em: -0.016 em each is the first step that brings them to 16 em
    expect(tightened.tracking).toBeCloseTo(-4 * TRACKING_STEP);
    expect(tightened.lines).toHaveLength(1);
    expect(tightened.overflow).toBeUndefined();
  });

  it("starts a book and its chapter in the middle of a column, and breaks at paragraphs", () => {
    const words = [...verse(1, 1, 1, 3), ...verse(2, 1, 1, 3), ...verse(2, 1, 2, 3)];
    const pages = lay(words, [page(2, [0, 9, 30])], [[6, 2]]);
    expect(described(pages)).toEqual([
      "Buch 1",
      "1|0 1 2",
      "Buch 2",
      // the asterisk stays with the verse before the paragraph
      "1|3 4 5 *",
      "(2 leer)",
      "|6 7 8",
    ]);
    // a chapter of one line still needs the height of its number
    expect(column(pages).lines.map((l) => l.height)).toEqual([4, 2, 4, 1, 2, 1]);
  });

  it("sets the asterisk of a new verse at the end of the column, or at the start of the next", () => {
    const short = [...verse(1, 1, 1, 3), ...verse(1, 1, 2, 3)];
    const room = lay(short, [page(2, [0, 3, 30]), page(3, [3, 6, 30])]);
    expect(described(room, 0)).toEqual(["Buch 1", "1|0 1 2 *"]);
    expect(described(room, 1)).toEqual(["|3 4 5"]);
    // 7 words fill the indented line of 13.7 em: no room for the star
    const full = [...verse(1, 1, 1, 7), ...verse(1, 1, 2, 2)];
    const none = lay(full, [page(2, [0, 7, 30]), page(3, [7, 9, 30])]);
    expect(described(none, 0)).toEqual(["Buch 1", "1|0 1 2 3 4 5 6"]);
    expect(described(none, 1)).toEqual(["|* 7 8"]);
  });
});

describe("turning through a printed edition", () => {
  const words = verse(1, 1, 1, 6);
  // pages 1 (right) to 4 of two columns; some columns hold nothing
  const pages = lay(words, [
    page(1, [0, 1, 30], [1, 1, 30]),
    page(2, [1, 2, 30], [2, 3, 30]),
    page(3, [3, 3, 30], [3, 3, 30]),
    page(4, [3, 3, 30], [3, 6, 30]),
  ]);
  const at = (p: number, c = 0): BookPosition => ({ page: p, column: c });

  it("pairs the pages by their sides", () => {
    expect(spreadShift(pages)).toBe(1);
    expect([0, 1, 2, 3].map((i) => spreadStart(i, 1))).toEqual([-1, 1, 1, 3]);
    expect(visibleWords(pages, at(0), "two")).toEqual({ start: 0, end: 1 });
    expect(visibleWords(pages, at(2), "two")).toEqual({ start: 1, end: 3 });
    expect(stepBook(pages, at(0), "two", 1)).toEqual(at(1));
    expect(stepBook(pages, at(2), "two", -1)).toEqual(at(0));
    expect(stepBook(pages, at(0), "two", -1)).toBeNull();
    expect(stepBook(pages, at(3), "two", 1)).toBeNull();
  });

  it("passes over pages and columns without words", () => {
    expect(stepBook(pages, at(1), "page", 1)).toEqual(at(3));
    expect(stepBook(pages, at(3), "page", -1)).toEqual(at(1));
    expect(stepBook(pages, at(0, 0), "column", 1)).toEqual(at(1, 0));
    expect(stepBook(pages, at(1, 1), "column", 1)).toEqual(at(3, 1));
    expect(stepBook(pages, at(3, 1), "column", -1)).toEqual(at(1, 1));
  });
});
