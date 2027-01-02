import { describe, expect, it } from "vitest";
import { pickReaderLayout, READER_LAYOUTS, readerColumns } from "./readerLayout";

const at = (rem: number) =>
  pickReaderLayout((query) => rem >= Number(/([\d.]+)rem/.exec(query)?.[1]));

describe("readerLayout", () => {
  it.each([
    [24, "sheet"],
    [63.9, "sheet"],
    [64, "sheet"],
    [79.9, "sheet"],
    [80, "over-left"],
    [119.9, "over-left"],
    [120, "over-right"],
    [160, "over-right"],
  ])("at %srem the word detail opens in %s", (rem, flyout) => {
    expect(at(rem).flyout).toBe(flyout);
  });

  it("falls back to the first entry when no query matches", () => {
    expect(pickReaderLayout(() => false)).toBe(READER_LAYOUTS[0]);
  });

  it("lists the widths in ascending order", () => {
    const widths = READER_LAYOUTS.map((layout) => Number.parseFloat(layout.minWidth));
    expect(widths).toEqual([...widths].sort((a, b) => a - b));
  });

  it.each([
    [24, "single", "single"],
    [64, "single", "single"],
    [80, "left", "none"],
    [120, "both", "right"],
  ])("at %srem the columns are %s, with the left one hidden %s", (rem, shown, hidden) => {
    expect(readerColumns(at(rem), [])).toBe(shown);
    expect(readerColumns(at(rem), ["left"])).toBe(hidden);
  });

  it("names every combination of two columns", () => {
    const two = { left: ["original"], right: ["tsk"] } as const;
    expect(readerColumns(two, [])).toBe("both");
    expect(readerColumns(two, ["left"])).toBe("right");
    expect(readerColumns(two, ["right"])).toBe("left");
    expect(readerColumns(two, ["left", "right"])).toBe("none");
  });

  it("offers all five tools on the left, or shares them between two columns", () => {
    expect(at(80).left).toEqual(["original", "lxx", "syntax", "tsk", "similar", "places"]);
    expect(at(120).left).toEqual(["original", "lxx", "syntax"]);
    expect(at(120).right).toEqual(["tsk", "similar", "places"]);
  });
});
