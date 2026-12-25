import { afterEach, expect, it, vi } from "vitest";
import { measureBookText } from "./bookMeasure";

afterEach(() => vi.restoreAllMocks());

it("measures on a German canvas, as the pages are set", () => {
  let lang = "";
  vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockImplementation(function (
    this: HTMLCanvasElement,
  ) {
    lang = this.lang;
    return { measureText: () => ({ width: 400 }) } as unknown as CanvasRenderingContext2D;
  } as unknown as typeof HTMLCanvasElement.prototype.getContext);
  expect(measureBookText("Schiff")).toBe(2);
  expect(lang).toBe("de");
});
