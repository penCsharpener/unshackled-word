import { describe, expect, it } from "vitest";
import { measureFromTable } from "@/test/fixtures/bookMeasure";
// the Elb1871 text of the repo (CC0); in the web container it is mounted at /assets (compose.yml)
import elberfelder from "../../../../../assets/elberfelder1871-theword-export.txt?raw";
import {
  activeWordOfPage,
  type BookGeometry,
  type BookLine,
  type BookPageLayout,
  type BookWord,
  CHAPTER_NUMBER_SCALE,
  DEFAULT_BOOK_GEOMETRY,
  layoutBook,
  MAX_GAP_SPACES,
  pageOfWord,
} from "./bookLayout";

/** The words as a fresh install splits them (`Elb1871WordParser`): per line by spaces, book by book. */
function readBooks(): Map<string, BookWord[]> {
  const books = new Map<string, BookWord[]>();
  for (const line of elberfelder.replace(/^\uFEFF/, "").split(/\r?\n/)) {
    if (!line) continue;
    const [reference = "", , text = ""] = line.split("||").map((part) => part.trim());
    const [book = "", position = ""] = reference.split("$");
    const [chapter, verse] = position.split(":").map(Number) as [number, number];
    let words = books.get(book);
    if (!words) {
      words = [];
      books.set(book, words);
    }
    for (const word of text.split(" ").filter(Boolean)) words.push({ chapter, verse, text: word });
  }
  return books;
}

const books = readBooks();
const space = measureFromTable(" ");

const layout = (words: BookWord[], geometry: BookGeometry = DEFAULT_BOOK_GEOMETRY) =>
  layoutBook({ title: "Buch", words, geometry, measure: measureFromTable });

const linesOf = (pages: BookPageLayout[]) =>
  pages.flatMap((page) => page.columns.flatMap((column) => column.lines));

function lineWidth(line: Extract<BookLine, { kind: "text" }>): number {
  const text = line.items.reduce((sum, item) => sum + measureFromTable(item.text), 0);
  return line.indent + text + (line.items.length - 1) * (space + line.wordSpacing);
}

/** Every violated rule of a layout, as a list: an empty one is a good layout. */
function problems(name: string, words: BookWord[], geometry: BookGeometry): string[] {
  const pages = layout(words, geometry);
  const found: string[] = [];
  let next = 0;
  for (const page of pages) {
    if (page.columns.length > geometry.columns) found.push(`${name} ${page.number}: columns`);
    for (const column of page.columns) {
      if (column.start !== next) found.push(`${name} ${page.number}: column starts at a gap`);
      const height = column.lines.reduce((sum, line) => sum + line.height, 0);
      if (height > geometry.linesPerColumn) found.push(`${name} ${page.number}: ${height} lines`);
      for (const line of column.lines) {
        if (line.kind !== "text") continue;
        if (lineWidth(line) > geometry.columnWidth + 1e-6) {
          found.push(`${name} ${page.number}: too wide ${line.items.map((i) => i.text).join(" ")}`);
        }
        if (space + line.wordSpacing > MAX_GAP_SPACES * space + 1e-9) {
          found.push(`${name} ${page.number}: gap too wide`);
        }
        for (const item of line.items) {
          if (item.word === null) continue;
          if (item.word !== next || item.text !== words[next]?.text) {
            found.push(`${name} ${page.number}: word ${next} missing or out of order`);
          }
          next = item.word + 1;
        }
      }
      if (column.end !== next) found.push(`${name} ${page.number}: column end`);
    }
  }
  if (next !== words.length) found.push(`${name}: ${next} of ${words.length} words`);
  return found;
}

describe("layoutBook", () => {
  it("sets every word of all 66 books once, in order, within its column", () => {
    expect(books.size).toBe(66);
    const found = [...books].flatMap(([name, words]) =>
      problems(name, words, DEFAULT_BOOK_GEOMETRY),
    );
    expect(found.slice(0, 10)).toEqual([]);
  }, 60_000);

  it("keeps the rules with one column, verses on new lines and few lines", () => {
    const geometry = {
      columns: 1,
      linesPerColumn: 30,
      columnWidth: 34,
      versePerLine: true,
      versePerLineChapters: "",
      chapterInMargin: false,
      indentParagraphs: false,
    } as const;
    const found = [...books].flatMap(([name, words]) => problems(name, words, geometry));
    expect(found.slice(0, 10)).toEqual([]);
  }, 60_000);

  it("breaks Philippians 2 as stored", () => {
    const words = books.get("Philippians") ?? [];
    const lines = linesOf(layout(words))
      .filter((line) => line.kind === "text")
      .filter((line) =>
        line.items.some((item) => item.word !== null && words[item.word]?.chapter === 2),
      )
      .map(
        (line) =>
          `${line.chapter ?? ""}|${line.verses.join(" ")}|${line.items.map((i) => i.text).join(" ")}`,
      );
    expect(lines).toMatchSnapshot();
  });

  it("starts with the book name, four lines high, and a chapter number beside two indented lines", () => {
    const lines = linesOf(layout(books.get("Philippians") ?? []));
    expect(lines[0]).toEqual({ kind: "title", text: "Buch", height: 4 });
    const first = lines[1];
    const second = lines[2];
    expect(first).toMatchObject({ kind: "text", chapter: 1, verses: [] });
    expect(first?.kind === "text" && first.indent).toBeGreaterThanOrEqual(2.3);
    expect(second?.kind === "text" && second.indent).toBe(first?.kind === "text" && first.indent);
  });

  it("leaves room for a chapter number of three digits", () => {
    const chapter = linesOf(layout(books.get("Psalms") ?? [])).find(
      (line) => line.kind === "text" && line.chapter === 119,
    );
    const number = measureFromTable("119", true) * CHAPTER_NUMBER_SCALE;
    expect(chapter?.kind === "text" && chapter.indent).toBeGreaterThan(number);
  });

  it("needs two free lines for a chapter and keeps a one-line chapter two lines high", () => {
    const words = [1, 2, 3].map((chapter) => ({ chapter, verse: 1, text: "Wort" }));
    const pages = layout(words, { ...DEFAULT_BOOK_GEOMETRY, linesPerColumn: 7 });
    expect(pages.flatMap((p) => p.columns.map((c) => c.lines.map((l) => l.height)))).toEqual([
      [4, 2],
      [2, 2],
    ]);
  });

  it("shares one margin entry between verses of a line and marks them with asterisks", () => {
    const words = [1, 2, 3].map((verse) => ({ chapter: 1, verse, text: "ja" }));
    const [, line] = linesOf(layout(words));
    expect(line).toMatchObject({ verses: [2, 3] });
    expect(line?.kind === "text" && line.items.map((i) => i.text)).toEqual([
      "ja",
      "*",
      "ja",
      "*",
      "ja",
    ]);
    const single = linesOf(layout(words, { ...DEFAULT_BOOK_GEOMETRY, versePerLine: true }));
    expect(single.slice(1).map((l) => l.kind === "text" && l.items.length)).toEqual([1, 1, 1]);
  });

  it("finds the page of a word and the verse that names the page", () => {
    const words = books.get("Philippians") ?? [];
    const pages = layout(words);
    const fourth = words.findIndex((w) => w.chapter === 4);
    const page = pages[pageOfWord(pages, fourth)];
    expect(page?.columns[0]?.start).toBeLessThanOrEqual(fourth);
    expect(page?.columns.at(-1)?.end).toBeGreaterThan(fourth);
    const active = activeWordOfPage(words, pages[1] as BookPageLayout);
    expect(words[active - 1]?.verse).not.toBe(words[active]?.verse);
  });
});
