import { describe, expect, it } from "vitest";
import { contrast, tokens } from "./contrast";

const SPEAKERS = ["jesus", "1", "2", "3", "4", "5", "6", "7", "8"];

describe.each([
  ["light", ':root,\n[data-theme="light"]'],
  ["dark", ':root[data-theme="dark"]'],
])("speaker colours, %s", (_, selector) => {
  const theme = tokens(selector);
  it.each(SPEAKERS)("speaker-%s is readable on every ground", (name) => {
    // surface-muted: the eye panel, the chips of Satzbau and the frame of a Septuagint addition (0041.5g)
    for (const ground of ["bg", "surface", "surface-muted", "mark-passage"]) {
      const color = theme.get(`speaker-${name}`);
      const background = theme.get(ground);
      expect(color && background, ground).toBeDefined();
      expect(contrast(color as number[], background as number[]), ground).toBeGreaterThanOrEqual(
        4.5,
      );
    }
  });
});
