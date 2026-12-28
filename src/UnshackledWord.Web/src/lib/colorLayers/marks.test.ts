import { describe, expect, it } from "vitest";
import { findLookalike, hasMark, letterClasses, marksOf, NO_MARKS, runsOfMarks } from "./marks";
import { moveStyle } from "./order";
import type { ColorMarks, ColorStyle } from "./types";

const style = (id: number, marks: Partial<ColorMarks>, sortOrder = id): ColorStyle => ({
  ...NO_MARKS,
  id,
  name: `S${id}`,
  sortOrder,
  spanCount: 0,
  bulkTagCount: 0,
  ...marks,
});

describe("marks", () => {
  it("knows whether a style has a mark", () => {
    expect(hasMark(NO_MARKS)).toBe(false);
    expect(hasMark({ ...NO_MARKS, italic: true })).toBe(true);
    expect(hasMark({ ...NO_MARKS, box: "red" })).toBe(true);
  });

  it("takes only the marks of a style, double only with quotation marks", () => {
    expect(marksOf(style(1, { underline: "green", quotesDouble: true }))).toEqual({
      ...NO_MARKS,
      underline: "green",
    });
  });

  it("makes one run per drawn mark; bold and italic are classes", () => {
    const marks: ColorMarks = { ...NO_MARKS, background: "pink", underline: "green", bold: true };
    expect(
      runsOfMarks(marks, 2, 5).map(({ kind, color, from, to }) => [kind, color, from, to]),
    ).toEqual([
      ["background", "pink", 2, 5],
      ["underline", "green", 2, 5],
    ]);
    expect(letterClasses(marks)).toBe("tag-bold");
  });

  it("finds a style that looks the same or differs in colour only", () => {
    const others = [
      style(1, { background: "pink", underline: "green" }),
      style(2, { background: "blue", underline: "green" }),
      style(3, { quotes: "red" }),
    ];
    const look = (marks: Partial<ColorMarks>) => {
      const found = findLookalike({ ...NO_MARKS, ...marks }, others);
      return found && [found.style.id, found.differs];
    };
    expect(look({ background: "blue", underline: "green" })).toEqual([2, "nothing"]);
    expect(look({ background: "grey", underline: "green" })).toEqual([1, "color"]);
    expect(look({ background: "pink" })).toBeUndefined();
    expect(look({ quotes: "blue", quotesDouble: true })).toBeUndefined();
    expect(look({})).toBeUndefined();
  });
});

describe("moveStyle", () => {
  const orders = (changed: ColorStyle[]) => changed.map(({ id, sortOrder }) => [id, sortOrder]);

  it("swaps two numbers, also with gaps", () => {
    const styles = [style(1, {}, 0), style(2, {}, 4), style(3, {}, 9)];
    expect(orders(moveStyle(styles, 2, -1))).toEqual([
      [3, 4],
      [2, 9],
    ]);
    expect(moveStyle(styles, 0, -1)).toEqual([]);
  });

  it("counts anew when numbers are not distinct", () => {
    const styles = [style(1, {}, 0), style(2, {}, 0), style(3, {}, 0)];
    expect(orders(moveStyle(styles, 1, 1))).toEqual([
      [3, 1],
      [2, 2],
    ]);
  });
});
