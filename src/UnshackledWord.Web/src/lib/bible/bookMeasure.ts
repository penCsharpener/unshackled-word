import { BOOK_FONT_FAMILY } from "./bookFont";
import type { MeasureText } from "./bookLayout";

/** Measured once per distinct text at this size and kept in em: the size on screen never enters the line breaking. */
const SIZE = 200;
const cache = { regular: new Map<string, number>(), semibold: new Map<string, number>() };
let context: CanvasRenderingContext2D | null = null;

/**
 * The pages are `lang="de"`, and the font joins fewer letters in German ("ff", "fi"): the canvas has to say the same,
 * or lines are measured narrower than they are set.
 */
function germanContext() {
  const canvas = document.createElement("canvas");
  canvas.lang = "de";
  return canvas.getContext("2d");
}

/** Only valid after `loadBookFont()` resolved. */
export const measureBookText: MeasureText = (text, semibold = false) => {
  const known = semibold ? cache.semibold : cache.regular;
  let width = known.get(text);
  if (width === undefined) {
    context ??= germanContext();
    if (!context) throw new Error("canvas not available");
    context.font = `${semibold ? 600 : 400} ${SIZE}px "${BOOK_FONT_FAMILY}"`;
    context.textRendering = "geometricPrecision";
    width = context.measureText(text).width / SIZE;
    known.set(text, width);
  }
  return width;
};
