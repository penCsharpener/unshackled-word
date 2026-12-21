import { describe, expect, it } from "vitest";
import type { PassOverview } from "./api";
import { chapterVerses, firstUnreadVerse, resumeChapter } from "./resume";

const overview = (
  chapters: Record<number, [number, number][]>,
  lastChapter?: PassOverview["lastChapter"],
): PassOverview => {
  const books = Object.entries(chapters).map(([id, list]) => ({
    bookId: Number(id),
    read: list.reduce((n, [read]) => n + read, 0),
    total: list.reduce((n, [, total]) => n + total, 0),
    chapters: list.map(([read, total], i) => ({ chapter: i + 1, read, total })),
  }));
  return {
    passId: 1,
    name: "Durchgang 1",
    read: books.reduce((n, b) => n + b.read, 0),
    total: books.reduce((n, b) => n + b.total, 0),
    lastChapter,
    books,
  };
};

describe("resumeChapter", () => {
  it("starts an empty read-through at the first chapter", () => {
    expect(
      resumeChapter(
        overview({
          1: [
            [0, 31],
            [0, 25],
          ],
        }),
      ),
    ).toEqual({ bookId: 1, chapter: 1, verses: chapterVerses({ total: 31 }), partial: false });
  });

  it("stays in the chapter marked last while it has unread verses", () => {
    const o = overview(
      {
        43: [
          [21, 21],
          [5, 25],
          [0, 36],
        ],
      },
      { bookId: 43, chapter: 2 },
    );
    expect(resumeChapter(o)).toEqual({
      bookId: 43,
      chapter: 2,
      verses: chapterVerses({ total: 25 }),
      partial: true,
    });
  });

  it("moves to the next chapter when the last one is complete", () => {
    const o = overview(
      {
        43: [
          [21, 21],
          [25, 25],
          [0, 36],
        ],
      },
      { bookId: 43, chapter: 2 },
    );
    expect(resumeChapter(o)).toEqual({
      bookId: 43,
      chapter: 3,
      verses: chapterVerses({ total: 36 }),
      partial: false,
    });
  });

  it("moves on to the first chapter of the next book", () => {
    const o = overview({ 1: [[3, 3]], 2: [[0, 4]] }, { bookId: 1, chapter: 1 });
    expect(resumeChapter(o)).toMatchObject({ bookId: 2, chapter: 1 });
  });

  it("wraps to the first unread chapter after the last book", () => {
    const o = overview(
      {
        1: [
          [1, 3],
          [3, 3],
        ],
        66: [[2, 2]],
      },
      { bookId: 66, chapter: 1 },
    );
    expect(resumeChapter(o)).toEqual({
      bookId: 1,
      chapter: 1,
      verses: chapterVerses({ total: 3 }),
      partial: true,
    });
  });

  it("has nothing to open when everything is read", () => {
    expect(resumeChapter(overview({ 1: [[3, 3]] }, { bookId: 1, chapter: 1 }))).toBeUndefined();
  });
});

describe("firstUnreadVerse", () => {
  it("finds the first gap", () => {
    expect(firstUnreadVerse([1, 2, 3, 4, 5, 6], [1, 2, 4])).toBe(3);
    expect(firstUnreadVerse([1, 2], [1, 2])).toBeUndefined();
  });
});

describe("chapterVerses", () => {
  it("starts at the first verse of the chapter (Psalm 143 has verses 2 to 13)", () => {
    expect(chapterVerses({ total: 3 })).toEqual([1, 2, 3]);
    const psalm = chapterVerses({ total: 12, firstVerse: 2 });
    expect([psalm[0], psalm.at(-1), psalm.length]).toEqual([2, 13, 12]);
  });
});
