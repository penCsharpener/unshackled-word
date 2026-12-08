import { describe, expect, it } from "vitest";
import { chapterKey, splitIntoBlocks } from "./blocks";
import type { LxxCoverageChapter } from "./coverage";

const ch = (book: number, chapter: number, units = 30): LxxCoverageChapter => ({
  bibleBookId: book,
  chapter,
  units,
  words: units * 10,
  aiTagged: 0,
  confirmed: 0,
});

const keys = (...pairs: [number, number][]) => new Set(pairs.map(([b, c]) => chapterKey(b, c)));

describe("splitIntoBlocks", () => {
  const coverage = [ch(1, 1), ch(1, 2), ch(1, 3), ch(1, 4), ch(8, 1), ch(8, 2), ch(8, 4)];

  it("joins chapters that follow each other and cuts at unselected chapters", () => {
    expect(splitIntoBlocks(coverage, keys([1, 1], [1, 2], [1, 4]))).toEqual([
      { book: 1, fromChapter: 1, toChapter: 2, units: 60 },
      { book: 1, fromChapter: 4, toChapter: 4, units: 30 },
    ]);
  });

  it("never crosses a book, and a gap in the chapter numbers alone does not cut a block", () => {
    // Ruth has no chapter 3 in this coverage: 2 and 4 are neighbours in the book's chapter list.
    expect(splitIntoBlocks(coverage, keys([1, 4], [8, 1], [8, 2], [8, 4]))).toEqual([
      { book: 1, fromChapter: 4, toChapter: 4, units: 30 },
      { book: 8, fromChapter: 1, toChapter: 4, units: 90 },
    ]);
  });

  it("cuts a block before it would pass the verse limit per run", () => {
    const big = [ch(19, 1, 1200), ch(19, 2, 1200), ch(19, 3, 1200), ch(19, 4, 100)];
    expect(splitIntoBlocks(big, keys([19, 1], [19, 2], [19, 3], [19, 4]))).toEqual([
      { book: 19, fromChapter: 1, toChapter: 2, units: 2400 },
      { book: 19, fromChapter: 3, toChapter: 4, units: 1300 },
    ]);
  });

  it("is empty without a selection and ignores unknown keys; input order does not matter", () => {
    expect(splitIntoBlocks(coverage, new Set())).toEqual([]);
    expect(splitIntoBlocks([...coverage].reverse(), keys([8, 2], [8, 1], [99, 1]))).toEqual([
      { book: 8, fromChapter: 1, toChapter: 2, units: 60 },
    ]);
  });
});
