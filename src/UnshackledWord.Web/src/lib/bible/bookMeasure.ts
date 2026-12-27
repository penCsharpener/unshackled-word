import { BOOK_FONT_FAMILY, HEBREW_FONT_FAMILY } from "./bookFont";
import type { BookScript, MeasureText } from "./bookLayout";

/** Measured once per distinct text at this size and kept in em: the size on screen never enters the line breaking. */
const SIZE = 200;

/**
 * The pages are `lang="de"`, and the font joins fewer letters in German ("ff", "fi"): the canvas has to say the same,
 * or lines are measured narrower than they are set. The same holds for the original languages.
 */
function measureIn(lang: string, family: string): MeasureText {
  const cache = { regular: new Map<string, number>(), semibold: new Map<string, number>() };
  let context: CanvasRenderingContext2D | null = null;
  return (text, semibold = false) => {
    const known = semibold ? cache.semibold : cache.regular;
    let width = known.get(text);
    if (width === undefined) {
      if (!context) {
        const canvas = document.createElement("canvas");
        canvas.lang = lang;
        context = canvas.getContext("2d");
      }
      if (!context) throw new Error("canvas not available");
      context.font = `${semibold ? 600 : 400} ${SIZE}px ${family}`;
      context.textRendering = "geometricPrecision";
      width = context.measureText(text).width / SIZE;
      known.set(text, width);
    }
    return width;
  };
}

/** Only valid after `loadBookFont()` resolved. */
export const measureBookText = measureIn("de", `"${BOOK_FONT_FAMILY}"`);

/** `he` only after the Hebrew font is loaded too (`useHebrewFont`); numbers and the asterisk come from the book font. */
const originals: Record<BookScript["lang"], MeasureText> = {
  grc: measureIn("grc", `"${BOOK_FONT_FAMILY}"`),
  he: measureIn("he", `"${HEBREW_FONT_FAMILY}", "${BOOK_FONT_FAMILY}"`),
};

export const measureOriginalText = (lang: BookScript["lang"]) => originals[lang];
