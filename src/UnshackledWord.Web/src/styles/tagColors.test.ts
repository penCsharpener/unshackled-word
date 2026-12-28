import { describe, expect, it } from "vitest";
import { TAG_COLORS } from "@/lib/bible/colorShapes";
import { contrast, tokens } from "./contrast";

const light = tokens(':root,\n[data-theme="light"]');
const token = (name: string) => {
  const value = light.get(name);
  expect(value, name).toBeDefined();
  return value as number[];
};

describe.each(TAG_COLORS)("tag colour %s", (color) => {
  it("leaves the text and the accent readable on its fill", () => {
    const fill = token(`tag-${color}-fill`);
    for (const text of ["fg", "accent"]) {
      expect(contrast(token(text), fill), text).toBeGreaterThanOrEqual(4.5);
    }
  });

  it("has a line that shows on the page and on every fill", () => {
    const line = token(`tag-${color}-line`);
    const grounds = ["bg", "surface", ...TAG_COLORS.map((other) => `tag-${other}-fill`)];
    for (const ground of grounds) {
      expect(contrast(line, token(ground)), ground).toBeGreaterThanOrEqual(3);
    }
  });
});
