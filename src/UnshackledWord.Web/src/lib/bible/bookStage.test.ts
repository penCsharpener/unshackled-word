import { describe, expect, it } from "vitest";
import { measureFromTable } from "@/test/fixtures/bookMeasure";
import { createWheelGate } from "./bookInput";
import { type BookWord, DEFAULT_BOOK_GEOMETRY, layoutBook } from "./bookLayout";
import {
  type BookPosition,
  type BookStage,
  bookFontSize,
  bookOffset,
  lastPosition,
  lineTop,
  pickBookStage,
  positionOfWord,
  stepBook,
  visibleWords,
} from "./bookStage";

const geometry = DEFAULT_BOOK_GEOMETRY;
const single = { ...geometry, columns: 1 as const, columnWidth: 34 };

describe("pickBookStage", () => {
  // centre areas of the table in roadmap 0040/03 (window minus header, bar and padding)
  it.each([
    ["390 × 844", 388, 704, "column", 14.6],
    ["820 × 1180", 794, 1016, "page", 15.2],
    ["1280 × 800", 630, 692, "page", 13.0],
    ["1600 × 900", 790, 792, "page", 16.0],
    ["1920 × 970", 700, 862, "page", 12.9],
    ["2560 × 1330", 1340, 1222, "two", 14.3],
    ["3840 × 2050", 2620, 1942, "two", 28.1],
  ] as const)("window %s", (_, width, height, stage, font) => {
    expect(pickBookStage(width, height, geometry, 12)).toBe(stage);
    expect(bookFontSize(width, height, geometry, stage)).toBeCloseTo(font, 0);
  });

  it("changes exactly at the smallest font", () => {
    // page 46.7 × 67 em
    expect(pickBookStage(93.4 * 12 + 1, 67 * 12, geometry, 12)).toBe("two");
    expect(pickBookStage(93.4 * 12 - 1, 67 * 12, geometry, 12)).toBe("page");
    expect(pickBookStage(2000, 67 * 12 - 1, geometry, 12)).toBe("page");
    expect(pickBookStage(48.3 * 12 + 1, 500, geometry, 12)).toBe("page");
    expect(pickBookStage(48.3 * 12 - 1, 500, geometry, 12)).toBe("column");
  });

  it("has a column stage with one column per page", () => {
    expect(pickBookStage(390, 700, single, 12)).toBe("column");
    expect(pickBookStage(500, 700, single, 12)).toBe("page");
    expect(bookFontSize(390, 700, single, "column")).toBeCloseTo(390 / (2.9 + 34 + 1.7), 5);
  });
});

/** Enough words for several pages: 4 chapters of 30 verses of 14 words. */
const words: BookWord[] = [1, 2, 3, 4].flatMap((chapter) =>
  Array.from({ length: 30 * 14 }, (_, i) => ({
    chapter,
    verse: Math.floor(i / 14) + 1,
    text: "Wort",
  })),
);
const pages = layoutBook({ title: "Buch", words, geometry, measure: measureFromTable });

/** Every part from the first to the end of the book (or back). */
function walk(stage: BookStage, from: BookPosition, step: -1 | 1) {
  const seen = [`${from.page}.${from.column}`];
  let at = stepBook(pages, from, stage, step);
  while (at) {
    seen.push(`${at.page}.${at.column}`);
    at = stepBook(pages, at, stage, step);
  }
  return seen;
}

describe("turning", () => {
  const first = { page: 0, column: 0 };
  const columns = pages.flatMap((page, p) => page.columns.map((_, c) => `${p}.${c}`));

  it("needs an odd page count for the cases below", () => {
    expect(pages.length % 2).toBe(1);
  });

  it("moves two pages at once, the last one alone", () => {
    const spreads = pages.flatMap((_, p) => (p % 2 === 0 ? [`${p}.0`] : []));
    expect(walk("two", first, 1)).toEqual(spreads);
    expect(walk("two", lastPosition(pages), -1).slice(1)).toEqual(spreads.reverse().slice(1));
    // from a right page the next spread is the next odd page
    expect(stepBook(pages, { page: 1, column: 1 }, "two", 1)).toEqual({ page: 2, column: 0 });
    const end = visibleWords(pages, { page: pages.length - 1, column: 0 }, "two");
    expect(end.end).toBe(words.length);
  });

  it("goes left, right, next left with one page", () => {
    expect(walk("page", first, 1)).toEqual(pages.map((_, p) => `${p}.0`));
    expect(walk("page", { page: pages.length - 1, column: 0 }, -1)).toEqual(
      pages.map((_, p) => `${p}.0`).reverse(),
    );
  });

  it("goes through every column of the open book", () => {
    expect(walk("column", first, 1)).toEqual(columns);
    expect(walk("column", lastPosition(pages), -1)).toEqual([...columns].reverse());
  });

  it("finds the part holding a word in every stage", () => {
    for (const word of [0, 500, 1000, words.length - 1]) {
      const at = positionOfWord(pages, word);
      for (const stage of ["two", "page", "column"] as const) {
        const { start, end } = visibleWords(pages, at, stage);
        expect(word).toBeGreaterThanOrEqual(start);
        expect(word).toBeLessThan(end);
      }
    }
  });
});

describe("bookOffset", () => {
  const font = 10;
  const page = 467;

  it("centres two pages and aligns one page to its outer margin", () => {
    expect(bookOffset("two", { page: 0, column: 0 }, geometry, 1000, font)).toBeCloseTo(33);
    expect(bookOffset("page", { page: 2, column: 0 }, geometry, 500, font)).toBe(0);
    expect(bookOffset("page", { page: 3, column: 0 }, geometry, 500, font)).toBeCloseTo(
      500 - 2 * page,
    );
  });

  it("aligns a left column to the left and a right column to the right", () => {
    const at = (p: number, column: number) =>
      bookOffset("column", { page: p, column }, geometry, 265, font);
    expect(at(0, 0)).toBeCloseTo(0);
    expect(at(1, 0)).toBeCloseTo(-page);
    // right column: its right margin ends at the right edge
    expect(at(0, 1)).toBeCloseTo(265 - page);
    expect(at(1, 1)).toBeCloseTo(265 - 2 * page);
  });

  it("aligns a single column by the side of its page", () => {
    expect(bookOffset("column", { page: 0, column: 0 }, single, 386, font)).toBeCloseTo(0);
    expect(bookOffset("column", { page: 1, column: 0 }, single, 386, font)).toBeCloseTo(386 - 796);
  });
});

it("knows the line of a word", () => {
  expect(lineTop(pages, { page: 0, column: 0 }, 0)).toBeCloseTo(2.8 + 4 * 1.25);
  const second = positionOfWord(pages, 0);
  const lower = lineTop(pages, second, 200);
  expect(lower).toBeGreaterThan(lineTop(pages, second, 0));
});

describe("createWheelGate", () => {
  it("turns once per gesture and locks for 350 ms", () => {
    const gate = createWheelGate();
    expect(gate(100, false, 1000)).toBe(1);
    expect(gate(100, false, 1200)).toBe("ignore");
    expect(gate(100, false, 1400)).toBe(1);
    expect(gate(-100, false, 1800)).toBe(-1);
  });

  it("ignores the momentum of a trackpad", () => {
    const gate = createWheelGate();
    const actions = Array.from({ length: 80 }, (_, i) => gate(30, false, 1000 + i * 16));
    expect(actions.filter((a) => a !== "ignore")).toEqual([1]);
  });

  it("does not turn with the gesture that scrolled to the end", () => {
    const gate = createWheelGate();
    expect(gate(100, true, 1000)).toBe("native");
    expect(gate(100, false, 1016)).toBe("ignore");
    expect(gate(100, false, 1500)).toBe(1);
  });
});

describe("the reader's window settings", () => {
  it("keeps one page with at most one page, even on a 4K screen", () => {
    expect(pickBookStage(2644, 1942, geometry, 12, 2)).toBe("two");
    expect(pickBookStage(2644, 1942, geometry, 12, 1)).toBe("page");
    expect(bookFontSize(2644, 1942, geometry, "page", 12)).toBeCloseTo(1942 / 67, 5);
  });

  it("goes by the smallest font, also for a part that scrolls", () => {
    expect(pickBookStage(700, 1100, geometry, 12)).toBe("page");
    expect(pickBookStage(700, 1100, geometry, 16)).toBe("column");
    expect(bookFontSize(2000, 500, geometry, "page", 20)).toBe(20);
  });
});
