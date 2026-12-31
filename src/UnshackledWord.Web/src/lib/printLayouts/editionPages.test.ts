import { describe, expect, it } from "vitest";
import type { BookWord } from "@/lib/bible/bookLayout";
import { editionWindow, pagesByBook, placeColumns, startOfPage, wordFinder } from "./editionPages";
import type { PrintColumns } from "./types";

const ref = (book: number, verse: number) => book * 1_000_000 + 1000 + verse;

/** Books 1 to 4, each one chapter of 3 verses of 4 words. */
const words: BookWord[] = [1, 2, 3, 4].flatMap((book) =>
  [1, 2, 3].flatMap((verse) =>
    [1, 2, 3, 4].map((position) => ({
      book,
      chapter: 1,
      verse,
      text: `w${book}.${verse}.${position}`,
      hebRefId: ref(book, verse),
      position,
    })),
  ),
);
const wordsOf = (first: number, last: number) =>
  words.filter((w) => (w.book as number) >= first && (w.book as number) <= last);

type Start = [page: number, column: number, book: number, verse: number, position: number];
const columns = (starts: Start[], more: Partial<PrintColumns> = {}): PrintColumns => ({
  printLayoutId: 1,
  columns: starts.map(([page, column, book, verse, position]) => ({
    page,
    column,
    hebRefId: ref(book, verse),
    position,
    estimated: true,
  })),
  ...more,
});

/** Pages 1 to 8 of one column each: book 1 on 1–2, book 2 from the middle of page 2, book 3 and 4 on 5–8. */
const data = columns([
  [1, 1, 1, 1, 1],
  [2, 1, 1, 2, 3],
  [3, 1, 2, 1, 3],
  [4, 1, 2, 3, 1],
  [5, 1, 3, 1, 1],
  [6, 1, 3, 2, 1],
  [7, 1, 3, 3, 3],
  [8, 1, 4, 2, 1],
]);
const even = { evenPagesLeft: true };
const numbers = (w: ReturnType<typeof editionWindow>) => w?.pages.map((p) => [p.number, p.side]);

describe("editionWindow", () => {
  it("takes the whole spreads with words of the book, and every book on them", () => {
    // page 1 is a right page on its own; book 1 ends on page 2 (left), whose right neighbour is page 3
    const one = editionWindow(even, data, 1, 4);
    expect(numbers(one)).toEqual([
      [1, "right"],
      [2, "left"],
      [3, "right"],
    ]);
    expect([one?.firstBook, one?.lastBook]).toEqual([1, 2]);
    expect([one?.hasPrevious, one?.hasNext]).toEqual([false, true]);
    // book 2 begins in the middle of page 2 and ends with page 4
    const two = editionWindow(even, data, 2, 4);
    expect(numbers(two)).toEqual([
      [2, "left"],
      [3, "right"],
      [4, "left"],
      [5, "right"],
    ]);
    expect([two?.firstBook, two?.lastBook]).toEqual([1, 3]);
    const four = editionWindow(even, data, 4, 4);
    expect(numbers(four)).toEqual([
      [6, "left"],
      [7, "right"],
      [8, "left"],
    ]);
    expect([four?.firstBook, four?.lastBook, four?.hasNext]).toEqual([3, 4, false]);
  });

  it("does not take a book that begins exactly on the next page", () => {
    // odd pages left: the spreads are 1–2, 3–4, 5–6; book 3 begins with page 5
    const two = editionWindow({ evenPagesLeft: false }, data, 2, 4);
    expect(numbers(two)).toEqual([
      [1, "left"],
      [2, "right"],
      [3, "left"],
      [4, "right"],
    ]);
    expect([two?.firstBook, two?.lastBook]).toEqual([1, 2]);
  });

  it("widens the window past a recorded start that contradicts its neighbours", () => {
    const broken = {
      ...data,
      columns: data.columns.map((c) =>
        c.page === 2 || c.page === 4
          ? { ...c, hebRefId: ref(4, 1), check: true, estimated: false }
          : c,
      ),
    };
    const two = editionWindow(even, broken, 2, 4);
    expect(two?.pages.map((p) => p.number)).toContain(2);
    expect(two?.pages.find((p) => p.number === 2)?.keys).toEqual([undefined]);
    // nothing is lost: the text is shared between the neighbours
    const placed = placeColumns(two as NonNullable<typeof two>, broken, 40, wordsOf(1, 3));
    const spans = placed.pages.flatMap((p) => p.columns);
    spans.forEach((span, i) => {
      expect(span.end).toBeGreaterThanOrEqual(span.start);
      if (i > 0) expect(span.start).toBe(spans[i - 1]?.end);
    });
    expect(spans[0]?.start).toBe(0);
  });
});

describe("placeColumns", () => {
  it("gives every word of the pages exactly one column, with paragraphs and short pages", () => {
    const more = columns([], {
      breaks: [
        { hebRefId: ref(2, 2), position: 1, emptyLinesBefore: 2 },
        { hebRefId: ref(2, 2), position: 3 },
        { hebRefId: ref(4, 1), position: 1, emptyLinesBefore: 1 },
      ],
      lineCounts: [{ page: 3, lineCount: 12 }],
    });
    const full = { ...data, breaks: more.breaks, lineCounts: more.lineCounts };
    const two = editionWindow(even, full, 2, 4) as NonNullable<ReturnType<typeof editionWindow>>;
    const loaded = wordsOf(1, 3);
    const { pages, breaks } = placeColumns(two, full, 40, loaded);
    expect(pages.map((p) => p.columns.map((c) => c.lines))).toEqual([[40], [12], [40], [40]]);
    const texts = pages.flatMap((p) =>
      p.columns.map((c) => [loaded[c.start]?.text, loaded[c.end - 1]?.text]),
    );
    expect(texts).toEqual([
      ["w1.2.3", "w2.1.2"],
      ["w2.1.3", "w2.2.4"],
      ["w2.3.1", "w2.3.4"],
      ["w3.1.1", "w3.1.4"],
    ]);
    // the paragraph of book 4 lies outside the pages
    expect([...breaks].map(([index, gap]) => [loaded[index]?.text, gap])).toEqual([
      ["w2.2.1", 2],
      ["w2.2.3", 0],
    ]);
  });
});

describe("wordFinder", () => {
  const verse = (bases: (number | undefined)[]): BookWord[] =>
    bases.map((position, i) => ({
      chapter: 1,
      verse: 1,
      text: String(i),
      hebRefId: ref(1, 1),
      position,
    }));

  it("follows the base positions of a revised verse", () => {
    const find = wordFinder(verse([undefined, 1, 3, 2, 5]));
    expect(find(ref(1, 1), 1)).toBe(0);
    expect(find(ref(1, 1), 3)).toBe(2);
    // gone: the next word that has a base
    expect(find(ref(1, 1), 4)).toBe(4);
  });

  it("takes the share of the verse without a base, and the next verse for a missing one", () => {
    const find = wordFinder([
      ...verse([undefined, undefined, undefined, undefined]),
      { chapter: 1, verse: 3, text: "x", hebRefId: ref(1, 3), position: 1 },
    ]);
    expect(find(ref(1, 1), 3)).toBe(2);
    expect(find(ref(1, 2), 1)).toBe(4);
    expect(find(ref(1, 9), 1)).toBe(5);
  });
});

describe("startOfPage", () => {
  it("names book and chapter where a page begins", () => {
    expect(startOfPage(data, 3)).toEqual({ bookId: 2, chapter: 1 });
    expect(startOfPage(data, 9)).toBeUndefined();
  });
});

describe("pagesByBook", () => {
  const numbersOf = (d: PrintColumns) =>
    pagesByBook(d, 4).map(({ bookId, pages }) => [bookId, pages.map((p) => p.number)]);

  it("lists a shared page under every book on it, and a book starting on a page only there", () => {
    expect(numbersOf(data)).toEqual([
      [1, [1, 2]],
      [2, [2, 3, 4]],
      [3, [5, 6, 7]],
      [4, [7, 8]],
    ]);
  });

  it("finds books that begin and end within one page", () => {
    const short = columns([
      [1, 1, 1, 1, 1],
      [1, 2, 1, 2, 1],
      [2, 1, 4, 2, 1],
    ]);
    expect(numbersOf(short)).toEqual([
      [1, [1]],
      [2, [1]],
      [3, [1]],
      [4, [1, 2]],
    ]);
  });

  it("counts recorded columns, and does not let a contradicting start move the books", () => {
    const mixed = columns([
      [1, 1, 1, 1, 1],
      [1, 2, 1, 3, 1],
      [2, 1, 4, 1, 2],
      [2, 2, 2, 2, 1],
      [3, 1, 3, 1, 1],
    ]);
    Object.assign(mixed.columns[0] as object, { estimated: false });
    Object.assign(mixed.columns[2] as object, { estimated: false, check: true });
    const books = pagesByBook(mixed, 4);
    expect(books[0]?.pages[0]).toMatchObject({ number: 1, columns: 2, recorded: 1, check: 0 });
    expect(books[1]?.pages.map((p) => [p.number, p.recorded, p.check])).toEqual([
      [1, 1, 0],
      [2, 1, 1],
    ]);
    expect(books.map((b) => b.bookId)).toEqual([1, 2, 3, 4]);
    expect(books[3]?.pages.map((p) => p.number)).toEqual([3]);
  });
});
