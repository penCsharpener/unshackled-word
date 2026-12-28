import { MARK_KINDS, type MarkKind, type PlacedRun, placeRuns } from "@/lib/bible/colorShapes";
import type { ColorMarks } from "./types";

export const NO_MARKS: ColorMarks = { quotesDouble: false, bold: false, italic: false };

export const hasMark = (marks: ColorMarks): boolean =>
  marks.bold || marks.italic || MARK_KINDS.some((kind) => marks[kind]);

/** Only the marks of a style, e.g. to save them again. */
export function marksOf(style: ColorMarks): ColorMarks {
  const marks: ColorMarks = {
    quotesDouble: style.quotes !== undefined && style.quotesDouble,
    bold: style.bold,
    italic: style.italic,
  };
  for (const kind of MARK_KINDS) if (style[kind]) marks[kind] = style[kind];
  return marks;
}

/** The marks of one style over the words `from`..`to`, for `ColorTagLayer`. */
export function runsOfMarks(marks: ColorMarks, from: number, to: number): PlacedRun[] {
  return placeRuns(
    MARK_KINDS.flatMap((kind, order) => {
      const color = marks[kind];
      if (!color) return [];
      return [{ kind, color, from, to, order, double: kind === "quotes" && marks.quotesDouble }];
    }),
  );
}

/** Classes of the letters: bold and italic are no part of the surface behind the text. */
export const letterClasses = (marks: ColorMarks): string =>
  [marks.bold && "tag-bold", marks.italic && "tag-italic"].filter(Boolean).join(" ");

const signature = (marks: ColorMarks, part: (kind: MarkKind) => string | undefined) =>
  [
    ...MARK_KINDS.map(part),
    marks.quotes && marks.quotesDouble ? "double" : "",
    marks.bold,
    marks.italic,
  ].join();

/** Another style that looks the same, or that only people with full colour vision can tell apart. */
export function findLookalike<T extends ColorMarks>(
  marks: ColorMarks,
  others: readonly T[],
): { style: T; differs: "nothing" | "color" } | undefined {
  if (!hasMark(marks)) return undefined;
  const look = (m: ColorMarks) => signature(m, (kind) => m[kind]);
  const shape = (m: ColorMarks) => signature(m, (kind) => (m[kind] ? kind : ""));
  const same = others.find((other) => look(other) === look(marks));
  if (same) return { style: same, differs: "nothing" };
  const near = others.find((other) => shape(other) === shape(marks));
  return near && { style: near, differs: "color" };
}
