import type { LineBox, TagSurface, WordBox } from "./colorShapes";

/** Punctuation after a word, German, Greek and Hebrew: an underline ends before it. */
const PUNCTUATION = /[.,;:!?·׃׀)\]]+$/;

let canvas: CanvasRenderingContext2D | null | undefined;

/** How far the baseline lies below the middle of a line of this font. */
function baselineBelowMiddle(style: CSSStyleDeclaration): number {
  canvas ??= document.createElement("canvas").getContext("2d");
  if (!canvas) return 0;
  canvas.font = `${style.fontSize} ${style.fontFamily}`;
  const metrics = canvas.measureText("x");
  return (metrics.fontBoundingBoxAscent - metrics.fontBoundingBoxDescent) / 2;
}

/** Positions of the words relative to `host`, whose text has one font size; undefined while nothing is laid out. */
export function measureWords(
  host: HTMLElement,
  words: readonly Element[],
): { surface: TagSurface; boxes: WordBox[] } | undefined {
  // the box around a slanted word is wider than the word
  host.classList.add("tag-measuring");
  try {
    return measure(host, words);
  } finally {
    host.classList.remove("tag-measuring");
  }
}

function measure(host: HTMLElement, words: readonly Element[]): ReturnType<typeof measureWords> {
  const line = words[0]?.getClientRects()[0];
  if (!line) return undefined;

  const style = getComputedStyle(host);
  const em = Number.parseFloat(style.fontSize);
  const lineHeight = Number.parseFloat(style.lineHeight) || em * 1.5;
  const rtl = style.direction === "rtl";
  const origin = host.getBoundingClientRect();
  const width = origin.width;
  const middle = (line.top + line.bottom) / 2 - origin.top;

  const range = document.createRange();
  const boxesOf = (text: Text, end: number): LineBox[] => {
    range.setStart(text, 0);
    range.setEnd(text, end);
    return [...range.getClientRects()]
      .filter((rect) => rect.width > 0.2)
      .map((rect) => {
        const [left, right] = [rect.left - origin.left, rect.right - origin.left];
        return {
          row: Math.round(((rect.top + rect.bottom) / 2 - origin.top - middle) / lineHeight),
          left: rtl ? width - right : left,
          right: rtl ? width - left : right,
        };
      });
  };

  const boxes = words.map((word): WordBox => {
    const text = word.firstChild;
    if (!(text instanceof Text)) return { full: [], trimmed: [] };
    const full = boxesOf(text, text.data.length);
    const letters = text.data.replace(PUNCTUATION, "").length;
    const trimmed = letters > 0 && letters < text.data.length ? boxesOf(text, letters) : full;
    return { full, trimmed };
  });
  return {
    surface: {
      width,
      height: origin.height,
      em,
      lineHeight,
      middle,
      baseline: baselineBelowMiddle(style),
      rtl,
    },
    boxes,
  };
}
