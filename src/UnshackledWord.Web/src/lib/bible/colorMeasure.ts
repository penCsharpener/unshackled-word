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
  /** Words of the original text (roadmap 0044.9f): counted by `data-tag-index`, in the script of their lines. */
  original?: boolean;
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
    const selector = column.original ? "[data-tag-index]" : "[data-word-index]";
    // the original text has its own size and, in Hebrew, direction; a column can hold lines of both Testaments
    const own = column.original ? lines.find((line) => line.querySelector(selector)) : undefined;
    const script = own ? getComputedStyle(own) : style;
    const rtl = script.direction === "rtl";
    const rows = lines.map((line, row) => {
      const rect = line.getBoundingClientRect();
      for (const word of line.querySelectorAll<HTMLElement>(selector)) {
        const index = column.original ? word.dataset.tagIndex : word.dataset.wordIndex;
        const box = boxes[Number(index) - column.first];
        const text = word.firstChild;
        if (!box || !(text instanceof Text)) continue;
        const add = (into: LineBox[], end: number) => {
          range.setStart(text, 0);
          range.setEnd(text, end);
          for (const r of range.getClientRects()) {
            if (r.width <= 0.2) continue;
            const [left, right] = [r.left - origin.left, r.right - origin.left];
            into.push(
              rtl
                ? { row, left: origin.width - right, right: origin.width - left }
                : { row, left, right },
            );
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
        indent: beyondParagraph(
          Number.parseFloat(getComputedStyle(line).paddingInlineStart),
          column.original ? Number.parseFloat(getComputedStyle(line).fontSize) : em,
        ),
      };
    });
    const lineHeight = (own && Number.parseFloat(script.lineHeight)) || 1.25 * em;
    return {
      boxes,
      surface: {
        width: origin.width,
        height: origin.height,
        em,
        lineHeight,
        middle: lineHeight / 2,
        baseline: baselineBelowMiddle(script),
        rtl,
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
  /** The lines do not all have the same distance (words with their lemma under them). */
  freeLines = false,
): { surface: TagSurface; boxes: WordBox[] } | undefined {
  // the box around a slanted word is wider than the word
  host.classList.add("tag-measuring");
  try {
    return measure(host, words, freeLines);
  } finally {
    host.classList.remove("tag-measuring");
  }
}

function measure(
  host: HTMLElement,
  words: readonly Element[],
  freeLines: boolean,
): ReturnType<typeof measureWords> {
  const line = words[0]?.getClientRects()[0];
  if (!line) return undefined;

  const style = getComputedStyle(host);
  const em = Number.parseFloat(style.fontSize);
  const lineHeight = Number.parseFloat(style.lineHeight) || em * 1.5;
  const rtl = style.direction === "rtl";
  const origin = host.getBoundingClientRect();
  const width = origin.width;
  const middle = (line.top + line.bottom) / 2 - origin.top;

  const lines: { top: number; bottom: number; indent: number }[] = [];
  /** The row of a rect: by the distance of the lines, or with `freeLines` in the order they appear. */
  const rowOf = (rect: DOMRect): number => {
    const [top, bottom] = [rect.top - origin.top, rect.bottom - origin.top];
    const centre = (top + bottom) / 2;
    if (!freeLines) return Math.round((centre - middle) / lineHeight);
    const found = lines.findIndex((l) => l.top < centre && centre < l.bottom);
    return found >= 0 ? found : lines.push({ top, bottom, indent: 0 }) - 1;
  };

  const range = document.createRange();
  const boxesOf = (text: Text, end: number): LineBox[] => {
    range.setStart(text, 0);
    range.setEnd(text, end);
    return [...range.getClientRects()]
      .filter((rect) => rect.width > 0.2)
      .map((rect) => {
        const [left, right] = [rect.left - origin.left, rect.right - origin.left];
        return {
          row: rowOf(rect),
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
      ...(freeLines && { lines }),
    },
    boxes,
  };
}
