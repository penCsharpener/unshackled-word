import { describe, expect, it } from "vitest";
import {
  type BookGeometry,
  type BookPageLayout,
  type BookScript,
  type BookTextLine,
  type BookWord,
  DEFAULT_BOOK_GEOMETRY,
  layoutBook,
  layoutColumns,
  MAX_LINE_VERSES,
  usedLines,
} from "./bookLayout";
import { lineTop, wordSpan } from "./bookStage";
import { cutOriginal, layoutOriginal, NO_TEXT, ORIGINAL_SCRIPTS } from "./originalPages";
import type { OriginalText, OriginalTextAddition, OriginalTextVerse } from "./types";

type Links = OriginalTextVerse["links"];
const MAQAF = "\u05BE";
const base = (count: number) => Array.from({ length: count }, (_, i) => ({ position: i + 1 }));
const verse = (count: number, links?: Links) => ({
  words: Array.from({ length: count }, (_, i) => `w${i}`),
  links,
});

describe("cutOriginal", () => {
  it("cuts between the words linked to both sides", () => {
    const links: Links = [
      [1, 0],
      [2, 1],
      [3, 2],
      [4, 3],
    ];
    expect(cutOriginal(verse(4, links), base(4), 3)).toBe(3);
  });

  it("separates the fewest links where they cross", () => {
    // the first German word belongs to the last original one: only that link is separated
    const links: Links = [
      [1, 5],
      [2, 0],
      [3, 1],
      [4, 2],
      [5, 3],
      [6, 4],
    ];
    expect(cutOriginal(verse(6, links), base(6), 4)).toBe(3);
  });

  it("takes the place nearest to the share among equals", () => {
    // nothing is linked between the first and the last word: every place from 1 to 9 is as good
    const links: Links = [
      [1, 0],
      [10, 9],
    ];
    expect(cutOriginal(verse(10, links), base(10), 7)).toBe(7);
  });

  it("cuts by share without links", () => {
    expect(cutOriginal(verse(10), base(20), 7)).toBe(4);
    expect(cutOriginal(verse(10, [[99, 3]]), base(20), 10)).toBe(5);
  });

  it("never goes backwards within a verse", () => {
    const links: Links = [
      [1, 4],
      [2, 3],
      [3, 0],
      [4, 1],
    ];
    const first = cutOriginal(verse(6), base(4), 2);
    expect(first).toBe(3);
    expect(cutOriginal(verse(6, links), base(4), 3, first)).toBeGreaterThanOrEqual(first);
    expect(cutOriginal(verse(6), base(4), 1, first)).toBe(first);
  });

  it("reaches the links of a revised verse through the positions of its base", () => {
    // the revision moved the last base word to the front and added one word
    const revised = [{ position: 3 }, {}, { position: 1 }, { position: 2 }];
    const links: Links = [
      [1, 0],
      [2, 1],
      [3, 2],
    ];
    // before the border stands only the word linked to w2: the cut at 0 or 3 separates least
    expect(cutOriginal(verse(3, links), revised, 1)).toBe(0);
    expect(cutOriginal(verse(3, links), revised, 3)).toBe(3);
  });

  it("moves before a group joined by a maqaf", () => {
    const words = ["a", `b${MAQAF}`, `c${MAQAF}`, "d", "e"];
    expect(cutOriginal({ words }, base(5), 3)).toBe(1);
    const links: Links = [
      [1, 0],
      [2, 1],
      [3, 2],
      [4, 3],
      [5, 4],
    ];
    expect([1, 4]).toContain(cutOriginal({ words, links }, base(5), 2));
  });
});

/** Half an em per letter; points and accents take no room. */
const measure = (text: string) => text.replace(/\p{M}/gu, "").length * 0.5;
const measureOf = () => measure;

/** Repeatable numbers from 0 to 1. */
function random(seed: number) {
  let state = seed;
  return () => {
    state = (state * 48271) % 2147483647;
    return state / 2147483647;
  };
}

interface Sample {
  words: BookWord[];
  text: OriginalText;
}

function sample(book: number, language: OriginalText["language"], chapters = 12): Sample {
  const next = random(book * 7919 + 1);
  const upTo = (n: number) => Math.floor(next() * n);
  const words: BookWord[] = [];
  const verses: OriginalTextVerse[] = [];
  let id = 0;
  for (let chapter = 1; chapter <= chapters; chapter++) {
    for (let v = 1; v <= 20; v++) {
      const hebRefId = book * 1_000_000 + chapter * 1000 + v;
      const german = 5 + upTo(30);
      for (let position = 1; position <= german; position++) {
        const revised = v % 5 === 0;
        words.push({
          chapter,
          verse: v,
          text: "x".repeat(2 + upTo(9)),
          book,
          hebRefId,
          position:
            revised && position % 4 === 0 ? undefined : revised ? german - position : position,
        });
      }
      const count = v === 7 ? 0 : 3 + upTo(22);
      const own = Array.from({ length: count }, (_, i) => {
        const text = "α".repeat(1 + upTo(9));
        if (language === "greek" || i === count - 1) return text;
        if (next() < 0.25) return text + MAQAF;
        return next() < 0.05 ? `${text} ׀` : text;
      });
      const links: Links = own.flatMap((_, i) =>
        next() < 0.8 ? [[1 + upTo(german), i] as [number, number]] : [],
      );
      verses.push({
        hebRefId,
        ids: own.map(() => ++id),
        words: own,
        ...(v % 3 > 0 && { links }),
      });
    }
  }
  return { words, text: { bibleBookId: book, text: "original", language, verses } };
}

const linesOf = (pages: readonly BookPageLayout[]) =>
  pages.flatMap((page) => page.columns.flatMap((column) => column.lines));
const textLines = (pages: readonly BookPageLayout[]) =>
  linesOf(pages).filter((line): line is BookTextLine => line.kind === "text");
const textOf = (line: BookTextLine) =>
  line.items.map((item, i) => (i > 0 && !item.glued ? " " : "") + item.text).join("");

/** Free layout, or a printed one whose columns and paragraphs begin anywhere. */
function pagesOf({ words }: Pick<Sample, "words">, geometry: BookGeometry, printed: boolean) {
  const titles = new Map<number, string>();
  words.forEach((word, i) => {
    if (words[i - 1]?.book !== word.book) titles.set(i, `Buch ${word.book}`);
  });
  if (!printed) {
    return { titles, pages: layoutBook({ title: "Buch", words, geometry, measure }) };
  }
  const breaks = new Map<number, number>();
  for (let i = 0; i < words.length; i += 97) breaks.set(i, i % 2);
  const size = 23;
  const starts = Array.from({ length: Math.ceil(words.length / size) }, (_, i) => i * size);
  const pages = layoutColumns({
    words,
    titles,
    geometry,
    measure,
    breaks,
    pages: Array.from({ length: Math.ceil(starts.length / 2) }, (_, page) => ({
      number: page + 1,
      side: page % 2 ? "right" : "left",
      estimated: false,
      columns: starts.slice(page * 2, page * 2 + 2).map((start) => ({
        start,
        end: Math.min(start + size, words.length),
        lines: 40,
      })),
    })),
  });
  return { titles, breaks, pages };
}

describe("layoutOriginal", () => {
  const greek = sample(66, "greek");
  const hebrew = sample(19, "hebrew");
  const both: Sample[] = [sample(39, "hebrew", 3), sample(40, "greek", 3)];
  const cases = [
    ["Greek", [greek]],
    ["Hebrew", [hebrew]],
    ["both Testaments", both],
  ] as const;

  for (const [name, samples] of cases) {
    for (const printed of [false, true]) {
      it(`shows every original word once and in order (${name}, ${printed ? "printed" : "free"})`, () => {
        const words = samples.flatMap((s) => s.words);
        const { pages, ...rest } = pagesOf({ words }, DEFAULT_BOOK_GEOMETRY, printed);
        const texts = new Map(samples.map((s) => [s.text.bibleBookId, s.text]));
        const original = layoutOriginal({
          ...rest,
          pages,
          words,
          texts,
          geometry: DEFAULT_BOOK_GEOMETRY,
          measureOf,
        });
        const items = textLines(original).flatMap((l) => l.items.filter((i) => i.word !== null));
        const expected = samples.flatMap((s) =>
          s.text.verses.flatMap((v) => (v.words.length > 0 ? v.words : [NO_TEXT])),
        );
        expect(items.map((i) => i.text)).toEqual(expected);
        expect(items.map((i) => i.word)).toEqual(expected.map((_, i) => i));

        // the frame stays that of the German pages
        const frame = (list: readonly BookPageLayout[]) =>
          list.map((p) => ({ ...p, columns: p.columns.map(({ start, end }) => [start, end]) }));
        expect(frame(original)).toEqual(frame(pages));
        // every verse is named once, by its number or its chapter
        const numbers = textLines(original).flatMap((l) => [
          ...(l.chapter === undefined ? [] : [1]),
          ...l.verses,
        ]);
        expect(numbers).toEqual(
          samples.flatMap((s) => s.text.verses.map((v) => v.hebRefId % 1000)),
        );
        for (const line of textLines(original)) {
          const lang: BookScript["lang"] =
            words[line.items.find((i) => i.verse)?.verse?.start ?? 0]?.book === 66 ||
            words[line.items.find((i) => i.verse)?.verse?.start ?? 0]?.book === 40
              ? "grc"
              : "he";
          expect(line.script?.lang).toBe(lang);
        }
      });
    }
  }

  const layout = (own: Sample, geometry = DEFAULT_BOOK_GEOMETRY) => {
    const { pages, ...rest } = pagesOf(own, geometry, false);
    const texts = new Map([[own.text.bibleBookId, own.text]]);
    return layoutOriginal({ ...rest, pages, words: own.words, texts, geometry, measureOf });
  };

  it.each([
    ["greek", greek, 1, 1.25],
    ["hebrew", hebrew, 1.2, 1.5],
  ] as const)("sets %s in its own size and line height", (language, own, size, lineHeight) => {
    expect(ORIGINAL_SCRIPTS[language]).toMatchObject({ size, lineHeight });
    const pages = layout(own);
    const lines = textLines(pages);
    for (const line of lines) {
      const { script } = line;
      if (!script) throw new Error("no script");
      // a chapter of one line has the height of its number
      const rows = line.height === (2 * script.size * script.lineHeight) / 1.25 ? 2 : 1;
      if (rows === 2) expect(line.chapter).toBeDefined();
      expect(line.height).toBeCloseTo((rows * script.size * script.lineHeight) / 1.25, 9);
      expect(script.size).toBeGreaterThanOrEqual(size * 0.85 - 1e-9);
      // no line is wider than its column, and a justified one fills it
      const text = textOf(line);
      const width = line.indent + measure(text) + (text.split(" ").length - 1) * line.wordSpacing;
      const column = DEFAULT_BOOK_GEOMETRY.columnWidth / script.size;
      expect(width).toBeLessThanOrEqual(column + 1e-6);
      if (line.wordSpacing > 0) expect(width).toBeCloseTo(column, 6);
    }
    expect(lines.some((line) => line.wordSpacing > 0)).toBe(true);
  });

  it("writes words joined by a maqaf without a space", () => {
    const texts = textLines(layout(hebrew)).map(textOf);
    expect(texts.some((text) => /־α/.test(text))).toBe(true);
    expect(texts.some((text) => /־ /.test(text))).toBe(false);
  });

  it("sets a column that does not fit smaller, then makes the page higher", () => {
    const words = sample(1, "hebrew", 1).words;
    const of = (count: number): Sample => ({
      words,
      text: {
        bibleBookId: 1,
        text: "original",
        language: "hebrew",
        verses: [...new Set(words.map((w) => w.hebRefId ?? 0))].map((hebRefId) => ({
          hebRefId,
          ids: [],
          words: Array.from({ length: count }, () => "αααα"),
        })),
      },
    });
    const geometry: BookGeometry = { ...DEFAULT_BOOK_GEOMETRY, columns: 1, linesPerColumn: 200 };
    const find = (from: number, test: (page: BookPageLayout) => boolean) => {
      for (let count = from; count < 200; count++) {
        const page = layout(of(count), geometry)[0];
        if (page && test(page)) return page;
      }
      throw new Error("not found");
    };
    const sizeOf = (page: BookPageLayout) => textLines([page])[0]?.script?.size ?? 0;
    const smaller = find(1, (page) => sizeOf(page) < 1.2);
    expect(smaller.columns[0]?.overflow).toBeUndefined();
    expect(usedLines(smaller.columns[0]?.lines ?? [])).toBeLessThanOrEqual(200 + 1e-9);
    const higher = find(1, (page) => page.columns[0]?.overflow !== undefined);
    expect(sizeOf(higher)).toBeCloseTo(1.2 * 0.85, 9);
  });

  it("marks a verse without text and keeps the German place of every verse", () => {
    const pages = layout(greek);
    const items = textLines(pages).flatMap((l) => l.items);
    const missing = items.filter((i) => i.verse?.missing);
    expect(missing).toHaveLength(12);
    expect(missing.every((i) => i.text === NO_TEXT && i.verse?.verse === 7)).toBe(true);
    for (const { verse: ref } of items) {
      if (ref) expect(greek.words[ref.start]?.verse).toBe(ref.verse);
    }
  });

  it("finds the line of a German word by its verse", () => {
    const pages = layout(hebrew);
    const column = pages[1]?.columns[0];
    const position = { page: 1, column: 0 };
    const rows = column?.lines ?? [];
    const row = rows.findIndex((l) => l.kind === "text" && l.verses.length > 0);
    const line = rows[row] as BookTextLine;
    const ref = line.items.findLast((i) => i.verse)?.verse;
    if (!ref) throw new Error("no verse");
    const top = 2.8 + usedLines(rows.slice(0, row)) * 1.25;
    expect(lineTop(pages, position, ref.start)).toBeCloseTo(top, 9);
    expect(lineTop(pages, position, ref.end - 1)).toBeCloseTo(top, 9);
    const span = wordSpan(pages, position, ref.start);
    const first = line.items.find((i) => i.verse === ref);
    expect(span?.row).toBe(row);
    expect(textOf(line).slice(span?.from, (span?.from ?? 0) + (span?.length ?? 0))).toBe(
      first?.text,
    );
  });
});

describe("layoutOriginal with the LXX", () => {
  const GERMAN = 10;
  /** One page with the given borders between its columns; ten German words per verse. */
  const lay = (
    own: readonly (Partial<OriginalTextVerse> & { words: string[] })[],
    borders: readonly number[],
    text: OriginalText["text"] = "lxx",
  ) => {
    const words: BookWord[] = own.flatMap((_, v) =>
      Array.from({ length: GERMAN }, (_, i) => ({
        chapter: 1,
        verse: v + 1,
        text: "xxx",
        book: 17,
        hebRefId: 17_001_001 + v,
        position: i + 1,
      })),
    );
    const starts = [0, ...borders];
    const geometry = DEFAULT_BOOK_GEOMETRY;
    const pages = layoutColumns({
      words,
      titles: new Map(),
      geometry,
      measure,
      breaks: new Map(),
      pages: [
        {
          number: 1,
          side: "left",
          estimated: false,
          columns: starts.map((start, i) => ({
            start,
            end: starts[i + 1] ?? words.length,
            lines: 45,
          })),
        },
      ],
    });
    const verses = own.map((verse, v) => ({ hebRefId: 17_001_001 + v, ids: [], ...verse }));
    return layoutOriginal({
      pages,
      words,
      titles: new Map(),
      geometry,
      measureOf,
      texts: new Map([[17, { bibleBookId: 17, text, language: "greek", verses }]]),
      labelOf: (label, book) => `${book}/${label}`,
    });
  };
  const columnsOf = (pages: readonly BookPageLayout[]) =>
    (pages[0]?.columns ?? []).map((column) =>
      column.lines.flatMap((line) =>
        line.kind === "text" ? line.items.filter((item) => item.word !== null) : [],
      ),
    );
  const addition = (label: string, before?: true): OriginalTextAddition => ({
    label,
    ids: [90, 91],
    words: [`${label}-a`, `${label}-b`],
    ...(before && { before }),
  });
  const four = ["α", "β", "γ", "δ"];

  it("puts additions with their label around the verse they belong to", () => {
    const pages = lay(
      [
        { ids: [1], words: ["α"], additions: [addition("A1", true), addition("A2")] },
        { ids: [2], words: ["β"] },
      ],
      [],
    );
    const items = columnsOf(pages)[0] ?? [];
    expect(items.map((i) => [i.text, i.addition, i.id])).toEqual([
      ["17/A1", "label", undefined],
      ["A1-a", "word", 90],
      ["A1-b", "word", 91],
      ["α", undefined, 1],
      ["17/A2", "label", undefined],
      ["A2-a", "word", 90],
      ["A2-b", "word", 91],
      ["β", undefined, 2],
    ]);
    expect(items.every((i) => i.verse?.lxx)).toBe(true);
    // the verse is named once, although its first word is an addition
    const lines = textLines(pages);
    expect(lines.filter((l) => l.chapter !== undefined)).toHaveLength(1);
    expect(lines.flatMap((l) => l.verses)).toEqual([2]);
  });

  it("cuts by share and leaves additions in the column in which the verse ends", () => {
    const [first, second] = columnsOf(
      lay([{ words: four, additions: [addition("A")] }, { words: ["ε"] }], [5]),
    );
    expect(first?.map((i) => i.text)).toEqual(["α", "β"]);
    expect(second?.map((i) => i.text)).toEqual(["γ", "δ", "17/A", "A-a", "A-b", "ε"]);
  });

  it("shows the dash of a verse without own words before its addition", () => {
    const items = columnsOf(lay([{ words: ["α"] }, { words: [], additions: [addition("A")] }], []));
    expect(items[0]?.map((i) => i.text)).toEqual(["α", NO_TEXT, "17/A", "A-a", "A-b"]);
    expect(items[0]?.[1]?.verse?.missing).toBe(true);
  });

  it("begins a new line where the numbers of verses without text no longer fit the margin", () => {
    const pages = lay(
      Array.from({ length: 9 }, () => ({ words: [] })),
      [],
    );
    const lines = textLines(pages);
    expect(Math.max(...lines.map((l) => l.verses.length))).toBe(MAX_LINE_VERSES);
    expect(lines.flatMap((l) => l.verses)).toEqual([2, 3, 4, 5, 6, 7, 8, 9]);
  });

  it("carries the ids and the words that are not in all editions", () => {
    const items = columnsOf(
      lay([{ ids: [7, 8], words: ["α", "β"], partial: [1] }], [], "original"),
    );
    expect(items[0]?.map((i) => [i.id, i.partial, i.verse?.lxx])).toEqual([
      [7, undefined, undefined],
      [8, true, undefined],
    ]);
  });

  it("gives both columns of a page the smaller size one of them needs", () => {
    const long = (count: number) => ({ words: Array.from({ length: count }, () => "αααααα") });
    const sizes = (count: number) =>
      (lay([long(count), long(20)], [GERMAN])[0]?.columns ?? []).map(
        (column) => column.lines.find((l): l is BookTextLine => l.kind === "text")?.script?.size,
      );
    expect(sizes(20)).toEqual([1, 1]);
    let count = 20;
    while (sizes(count)[0] === 1) count += 5;
    expect(sizes(count)[0]).toBeLessThan(1);
    expect(sizes(count)[1]).toBe(sizes(count)[0]);
  });
});
