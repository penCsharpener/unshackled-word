import { PARAGRAPH_INDENT } from "./bookLayout";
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

/** What a surface draws from: the boxes of its words by running index, and the options only the page knows. */
export interface Measured {
  surface: TagSurface;
  boxes: WordBox[];
  options?: { cutStart?: boolean; cutEnd?: boolean };
}

/** The words of a book column, as running indexes of the Bible book. */
export interface ColumnWords {
  first: number;
  last: number;
  /** The first word is the rest of a broken one, the last one its beginning. */
  cutStart: boolean;
  cutEnd: boolean;
}

/**
 * The words of one book column (roadmap 0044.7f): rows are its lines, whatever their height, and a word without an element
 * (not loaded yet, another Bible book) keeps its place in the index.
 */
export function measureColumn(host: HTMLElement, column: ColumnWords): Measured | undefined {
  const lines = [...host.querySelectorAll<HTMLElement>(":scope > .book-line")];
  if (!lines[0]?.getClientRects().length) return undefined;
  host.classList.add("tag-measuring");
  try {
    const style = getComputedStyle(host);
    const em = Number.parseFloat(style.fontSize);
    const origin = host.getBoundingClientRect();
    const boxes: WordBox[] = Array.from(
      { length: Math.max(column.last - column.first + 1, 0) },
      () => ({ full: [], trimmed: [] }),
    );
    const range = document.createRange();
    const rows = lines.map((line, row) => {
      const rect = line.getBoundingClientRect();
      for (const word of line.querySelectorAll<HTMLElement>("[data-word-index]")) {
        const box = boxes[Number(word.dataset.wordIndex) - column.first];
        const text = word.firstChild;
        if (!box || !(text instanceof Text)) continue;
        const add = (into: LineBox[], end: number) => {
          range.setStart(text, 0);
          range.setEnd(text, end);
          for (const r of range.getClientRects()) {
            if (r.width <= 0.2) continue;
            into.push({ row, left: r.left - origin.left, right: r.right - origin.left });
          }
        };
        add(box.full, text.data.length);
        const letters = text.data.replace(PUNCTUATION, "").length;
        add(box.trimmed, letters > 0 ? letters : text.data.length);
      }
      return {
        top: rect.top - origin.top,
        bottom: rect.bottom - origin.top,
        // the outline follows the room of the chapter number, not the indent of a paragraph
        indent: beyondParagraph(Number.parseFloat(getComputedStyle(line).paddingInlineStart), em),
      };
    });
    const lineHeight = 1.25 * em;
    return {
      boxes,
      surface: {
        width: origin.width,
        height: origin.height,
        em,
        lineHeight,
        middle: lineHeight / 2,
        baseline: baselineBelowMiddle(style),
        rtl: false,
        lines: rows,
        printedHyphens: true,
      },
      options: { cutStart: column.cutStart, cutEnd: column.cutEnd },
    };
  } finally {
    host.classList.remove("tag-measuring");
  }
}

const beyondParagraph = (indent: number, em: number) =>
  indent > (PARAGRAPH_INDENT + 0.1) * em ? indent : 0;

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
