import { describe, expect, it } from "vitest";
import { taggingLayers } from "./tagging";

describe("taggingLayers", () => {
  it("is empty without words or tags", () => {
    expect(taggingLayers(0, 0, 0)).toEqual({ ai: 0, ok: 0 });
    expect(taggingLayers(100, 0, 0)).toEqual({ ai: 0, ok: 0 });
  });

  it("is fully green when every word is confirmed and fully yellow when every word is AI-tagged", () => {
    expect(taggingLayers(100, 0, 100)).toEqual({ ai: 0, ok: 10 });
    expect(taggingLayers(100, 100, 0)).toEqual({ ai: 10, ok: 0 });
  });

  it("goes from empty straight to green when there is no AI (no yellow detour)", () => {
    expect(taggingLayers(100, 0, 40)).toEqual({ ai: 0, ok: 4 });
  });

  it("mixes by share: half AI, half confirmed is yellow fully under green at 50 %", () => {
    // visible: 50 % green, 50 % yellow, 0 % surface
    expect(taggingLayers(100, 50, 50)).toEqual({ ai: 10, ok: 5 });
    // 20 % AI, 40 % confirmed: yellow covers a third of the rest
    expect(taggingLayers(100, 20, 40)).toEqual({ ai: 3, ok: 4 });
  });

  it("shows a single word and never rounds an unfinished chapter up to done", () => {
    expect(taggingLayers(900, 1, 0)).toEqual({ ai: 1, ok: 0 });
    expect(taggingLayers(900, 0, 1)).toEqual({ ai: 0, ok: 1 });
    expect(taggingLayers(900, 0, 899)).toEqual({ ai: 0, ok: 9 });
  });

  it("clamps counts that overshoot the total", () => {
    expect(taggingLayers(10, 8, 8)).toEqual({ ai: 10, ok: 8 });
  });
});
