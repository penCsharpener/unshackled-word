import { describe, expect, it } from "vitest";
import { pickReaderLayout, READER_LAYOUTS } from "./readerLayout";

const at = (rem: number) =>
  pickReaderLayout((query) => rem >= Number(/([\d.]+)rem/.exec(query)?.[1]));

describe("readerLayout", () => {
  it.each([
    [24, "sheet"],
    [63.9, "sheet"],
    [64, "margin-right"],
    [160, "margin-right"],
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
});
