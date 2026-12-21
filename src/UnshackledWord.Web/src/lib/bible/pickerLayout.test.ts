import { describe, expect, it } from "vitest";
import { moveInPicker, splitIntoColumns } from "./pickerLayout";

const columns = [
  [1, 2, 3],
  [4, 5, 6],
  [7, 8],
];
const book = (id: number) => ({ area: "book", id }) as const;
const chapter = (n: number) => ({ area: "chapter", chapter: n }) as const;

describe("splitIntoColumns", () => {
  it("fills the columns top to bottom, the first ones taking the extra item", () => {
    expect(splitIntoColumns([1, 2, 3, 4, 5], 2)).toEqual([
      [1, 2, 3],
      [4, 5],
    ]);
    expect(
      splitIntoColumns(
        Array.from({ length: 39 }, (_, i) => i),
        3,
      ).map((c) => c.length),
    ).toEqual([13, 13, 13]);
    expect(
      splitIntoColumns(
        Array.from({ length: 27 }, (_, i) => i),
        2,
      ).map((c) => c.length),
    ).toEqual([14, 13]);
  });
});

describe("moveInPicker", () => {
  it("runs along a column and on into the next", () => {
    expect(moveInPicker(book(1), "ArrowDown", columns, 1, 5)).toEqual(book(2));
    expect(moveInPicker(book(3), "ArrowDown", columns, 1, 5)).toEqual(book(4));
    expect(moveInPicker(book(4), "ArrowUp", columns, 1, 5)).toEqual(book(3));
    expect(moveInPicker(book(1), "ArrowUp", columns, 1, 5)).toBeNull();
  });

  it("jumps to the same row of the neighbouring column, clamped to its last book", () => {
    expect(moveInPicker(book(2), "ArrowRight", columns, 1, 5)).toEqual(book(5));
    expect(moveInPicker(book(6), "ArrowRight", columns, 1, 5)).toEqual(book(8));
    expect(moveInPicker(book(5), "ArrowLeft", columns, 1, 5)).toEqual(book(2));
    expect(moveInPicker(book(1), "ArrowLeft", columns, 1, 5)).toBeNull();
  });

  it("leaves the last column for the chapters and comes back", () => {
    expect(moveInPicker(book(8), "ArrowDown", columns, 8, 5)).toEqual(chapter(1));
    expect(moveInPicker(book(8), "ArrowRight", columns, 8, 5)).toEqual(chapter(1));
    expect(moveInPicker(book(8), "ArrowDown", columns, 8, 0)).toBeNull();
    expect(moveInPicker(chapter(1), "ArrowUp", columns, 8, 5)).toEqual(book(8));
    expect(moveInPicker(chapter(1), "ArrowLeft", columns, 8, 5)).toEqual(book(8));
  });

  it("moves in rows of ten through the chapters", () => {
    expect(moveInPicker(chapter(5), "ArrowRight", columns, 1, 150)).toEqual(chapter(6));
    expect(moveInPicker(chapter(10), "ArrowRight", columns, 1, 150)).toEqual(chapter(11));
    expect(moveInPicker(chapter(11), "ArrowDown", columns, 1, 150)).toEqual(chapter(21));
    expect(moveInPicker(chapter(21), "ArrowUp", columns, 1, 150)).toEqual(chapter(11));
    expect(moveInPicker(chapter(150), "ArrowRight", columns, 1, 150)).toBeNull();
    expect(moveInPicker(chapter(150), "ArrowDown", columns, 1, 150)).toBeNull();
  });

  it("drops to the last chapter when the row below is shorter", () => {
    expect(moveInPicker(chapter(9), "ArrowDown", columns, 1, 14)).toEqual(chapter(14));
    expect(moveInPicker(chapter(14), "ArrowDown", columns, 1, 14)).toBeNull();
  });
});
