import { describe, expect, it } from "vitest";
import css from "@/styles/index.css?raw";

/** Relative luminance of an `oklch()` token (WCAG), clipped to sRGB. */
function luminance([l, c, h]: number[]): number {
  const a = (c as number) * Math.cos(((h as number) * Math.PI) / 180);
  const b = (c as number) * Math.sin(((h as number) * Math.PI) / 180);
  const long = ((l as number) + 0.3963377774 * a + 0.2158037573 * b) ** 3;
  const medium = ((l as number) - 0.1055613458 * a - 0.0638541728 * b) ** 3;
  const short = ((l as number) - 0.0894841775 * a - 1.291485548 * b) ** 3;
  const [r, g, bl] = [
    4.0767416621 * long - 3.3077115913 * medium + 0.2309699292 * short,
    -1.2684380046 * long + 2.6097574011 * medium - 0.3413193965 * short,
    -0.0041960863 * long - 0.7034186147 * medium + 1.707614701 * short,
  ].map((v) => Math.min(1, Math.max(0, v))) as [number, number, number];
  return 0.2126 * r + 0.7152 * g + 0.0722 * bl;
}

function contrast(a: number[], b: number[]): number {
  const [low, high] = [luminance(a), luminance(b)].sort((x, y) => x - y) as [number, number];
  return (high + 0.05) / (low + 0.05);
}

/** The `--uw-*` colours written in the block that starts with `selector`. */
function tokens(selector: string): Map<string, number[]> {
  const start = css.indexOf(`\n${selector} {\n  color-scheme`);
  const before = css.lastIndexOf(`\n${selector} {`, css.indexOf("--uw-bg:", start));
  const block = css.slice(before, css.indexOf("\n}", before));
  return new Map(
    [...block.matchAll(/--uw-([\w-]+): oklch\(([\d.]+) ([\d.]+) ([\d.]+)\)/g)].map((m) => [
      m[1] as string,
      [Number(m[2]), Number(m[3]), Number(m[4])],
    ]),
  );
}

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
