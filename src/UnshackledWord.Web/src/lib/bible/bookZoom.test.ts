import { describe, expect, it, vi } from "vitest";
import { DEFAULT_BOOK_GEOMETRY, layoutBook } from "@/lib/bible/bookLayout";
import { measureFromTable } from "@/test/fixtures/bookMeasure";
import { alignsRight, wordSpan } from "./bookStage";
import { anchorShift, clampZoom, createBookZoom, stepZoom, wheelZoom } from "./bookZoom";

describe("bookZoom", () => {
  it("steps through the fixed sizes, also from one in between", () => {
    const up = [1];
    while ((up.at(-1) as number) < 3) up.push(stepZoom(up.at(-1) as number, 1));
    expect(up).toEqual([1, 1.25, 1.5, 2, 2.5, 3]);
    expect(stepZoom(1.7, 1)).toBe(2);
    expect(stepZoom(1.7, -1)).toBe(1.5);
    expect(stepZoom(3, 1)).toBe(3);
    expect(stepZoom(1, -1)).toBe(1);
  });

  it("zooms continuously by the wheel between 100 and 300 %", () => {
    expect(wheelZoom(1, -5)).toBeCloseTo(1.051, 2);
    expect(wheelZoom(1, -100)).toBeCloseTo(Math.exp(0.25));
    expect(wheelZoom(1, 100)).toBe(1);
    expect(wheelZoom(2.9, -100)).toBe(3);
    expect(clampZoom(1.001)).toBe(1);
    expect(clampZoom(Number.NaN)).toBe(1);
  });

  it("keeps the anchored point of the page in place", () => {
    const before = { left: 10, top: 20, width: 100, height: 200 };
    const after = { left: 10, top: 20, width: 200, height: 400 };
    const at = { x: 60, y: 70 };
    expect(anchorShift(before, after, { from: at, to: at })).toEqual({ x: 50, y: 50 });
    expect(anchorShift(before, after, { from: at, to: { x: 70, y: 70 } })).toEqual({
      x: 40,
      y: 50,
    });
  });

  it("tells its subscribers of changes only", () => {
    const zoom = createBookZoom();
    const listener = vi.fn();
    const stop = zoom.subscribe(listener);
    zoom.set(1);
    expect(listener).not.toHaveBeenCalled();
    zoom.set(5);
    zoom.set(3);
    expect(listener).toHaveBeenCalledTimes(1);
    expect(zoom.get()).toBe(3);
    stop();
    zoom.set(2);
    expect(listener).toHaveBeenCalledTimes(1);
  });

  it("knows the outer edge of a part and where a word stands in its line", () => {
    const geometry = DEFAULT_BOOK_GEOMETRY;
    expect(alignsRight("two", { page: 1, column: 0 }, geometry)).toBe(false);
    expect(alignsRight("page", { page: 0, column: 0 }, geometry)).toBe(false);
    expect(alignsRight("page", { page: 1, column: 0 }, geometry)).toBe(true);
    expect(alignsRight("column", { page: 1, column: 0 }, geometry)).toBe(false);
    expect(alignsRight("column", { page: 0, column: 1 }, geometry)).toBe(true);
    const words = Array.from({ length: 30 }, (_, i) => ({ chapter: 1, verse: 1, text: `W${i}` }));
    const pages = layoutBook({ title: "Buch", words, geometry, measure: measureFromTable });
    const span = wordSpan(pages, { page: 0, column: 0 }, 1);
    const line = pages[0]?.columns[0]?.lines[span?.row ?? 0];
    const text = line?.kind === "text" ? line.items.map((item) => item.text).join(" ") : "";
    expect(text.slice(span?.from, (span?.from ?? 0) + (span?.length ?? 0))).toBe("W1");
  });
});
