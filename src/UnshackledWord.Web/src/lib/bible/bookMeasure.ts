import { BOOK_FONT_FAMILY } from "./bookFont";
import type { MeasureText } from "./bookLayout";

/** Measured once per distinct text at this size and kept in em: the size on screen never enters the line breaking. */
const SIZE = 200;
const cache = { regular: new Map<string, number>(), semibold: new Map<string, number>() };
let context: CanvasRenderingContext2D | null = null;

/** Only valid after `loadBookFont()` resolved. */
export const measureBookText: MeasureText = (text, semibold = false) => {
  const known = semibold ? cache.semibold : cache.regular;
  let width = known.get(text);
  if (width === undefined) {
    context ??= document.createElement("canvas").getContext("2d");
    if (!context) throw new Error("canvas not available");
    context.font = `${semibold ? 600 : 400} ${SIZE}px "${BOOK_FONT_FAMILY}"`;
    context.textRendering = "geometricPrecision";
    width = context.measureText(text).width / SIZE;
    known.set(text, width);
  }
  return width;
};
