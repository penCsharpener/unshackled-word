/**
 * Geometry of the colour tags (roadmap 0044, 06-rendering.md): boxes of words in, shapes of the surface behind the text
 * out. Pure, because jsdom has no layout; `colorMeasure.ts` reads the boxes from the page.
 */

export const TAG_COLORS = [
  "yellow",
  "orange",
  "red",
  "pink",
  "purple",
  "blue",
  "teal",
  "green",
  "brown",
  "grey",
] as const;
export type PaletteColor = (typeof TAG_COLORS)[number];
/** A colour of the palette, or a user's own as `#rrggbb`. */
export type TagColor = PaletteColor | `#${string}`;

export const isCustomColor = (color: TagColor): color is `#${string}` => color.startsWith("#");

/** The marks drawn on the surface, in the order of the style form. Bold and italic belong to the letters. */
export const MARK_KINDS = [
  "background",
  "brackets",
  "quotes",
  "underline",
  "dottedUnderline",
  "box",
  "circle",
  "marginLine",
] as const;
export type MarkKind = (typeof MARK_KINDS)[number];

/** One mark over neighbouring words `from`..`to` (inclusive, running word indexes). */
export interface TagRun {
  kind: MarkKind;
  color: TagColor;
  from: number;
  to: number;
  /** Age of the tag: of two runs of equal length the lower one counts as longer. */
  order: number;
  /** Double instead of single quotation marks. */
  double?: boolean;
}

/** A run with its place among the marks that share its room: 0 = nearest to the letters, for outlines the outermost. */
export interface PlacedRun extends TagRun {
  lane: number;
}

/** Part of a word on one line; `left` / `right` count from the edge where the script begins. */
export interface LineBox {
  row: number;
  left: number;
  right: number;
}

/** A word as measured; more than one box if it is broken over lines. `trimmed` leaves out the punctuation after it. */
export interface WordBox {
  full: LineBox[];
  trimmed: LineBox[];
}

/** The surface in px. */
export interface TagSurface {
  width: number;
  height: number;
  em: number;
  lineHeight: number;
  /** Middle of the first line. */
  middle: number;
  /** Baseline below the middle of a line. */
  baseline: number;
  rtl: boolean;
  /**
   * The lines by row, where they do not all have the same distance (a book column): their place and their indent from
   * the start side. Without it every row is `lineHeight` below the one before.
   */
  lines?: readonly { top: number; bottom: number; indent: number }[];
  /** The hyphen of a broken word belongs to its text (the book); else it is added by the browser. */
  printedHyphens?: boolean;
}

export interface ShapeOptions {
  /** Running index of the first word on the surface. */
  first: number;
  /** Side of the margin line, whatever the script. */
  marginSide?: "left" | "right";
  /** Draws a run that goes on in the next surface down to the edge, so nothing is open between two verses. */
  throughGaps?: boolean;
  /** Underlines drawn: three in the running text, two in the book. */
  underlines?: number;
  /** Puts underlines lower: Hebrew has points below the letters. */
  pointed?: boolean;
  /** The first word began before this surface, the last one goes on after it: a word broken between two columns. */
  cutStart?: boolean;
  cutEnd?: boolean;
  /** Distance of the first margin line from the text and between two, in em. */
  marginGap?: readonly [first: number, next: number];
}

export type TagShape =
  | { type: "area"; color: TagColor; x: number; y: number; width: number; height: number }
  | {
      type: "line";
      color: TagColor;
      x1: number;
      y1: number;
      x2: number;
      y2: number;
      width: number;
      /** Distance of round dots; without it a solid line. */
      dots?: number;
    }
  | { type: "path"; color: TagColor; d: string; width: number };

type Point = readonly [x: number, y: number];

/** The part of a run on one line. */
interface Row {
  row: number;
  left: number;
  right: number;
  top: number;
  bottom: number;
  base: number;
}

const OUTLINES: readonly MarkKind[] = ["brackets", "quotes", "box", "circle"];
const MARGIN_LINES = 3;
const LINE_WIDTH = 0.075;

const round = (value: number) => Math.round(value * 100) / 100;
const lengthOf = (run: TagRun) => run.to - run.from + 1;
const overlap = (a: TagRun, b: TagRun) => a.from <= b.to && b.from <= a.to;

/**
 * Gives every run its place among the others, from the tags alone, so every reader sees the same: the longer run first.
 * Margin lines stand beside each other as soon as they share a verse (`verseOf`), not only a word.
 */
export function placeRuns(
  runs: readonly TagRun[],
  verseOf: (word: number) => number = () => 0,
): PlacedRun[] {
  const placed: PlacedRun[] = runs
    .map((run) => ({ ...run, lane: 0 }))
    .sort(
      (a, b) =>
        lengthOf(b) - lengthOf(a) ||
        a.order - b.order ||
        MARK_KINDS.indexOf(a.kind) - MARK_KINDS.indexOf(b.kind),
    );
  const shareVerse = (a: TagRun, b: TagRun) =>
    verseOf(a.from) <= verseOf(b.to) && verseOf(b.from) <= verseOf(a.to);

  /** The first lane no longer run in the way uses. */
  const spread = (kinds: readonly MarkKind[], meets: (a: TagRun, b: TagRun) => boolean) => {
    const done: PlacedRun[] = [];
    for (const run of placed) {
      if (!kinds.includes(run.kind)) continue;
      const used = new Set(done.filter((other) => meets(other, run)).map((other) => other.lane));
      while (used.has(run.lane)) run.lane++;
      done.push(run);
    }
  };
  spread(["underline", "dottedUnderline"], overlap);
  spread(["marginLine"], shareVerse);

  // Outlines lie inside each other, so one goes further in than every one around it.
  const outer: PlacedRun[] = [];
  for (const run of placed) {
    if (!OUTLINES.includes(run.kind)) continue;
    run.lane = Math.max(
      0,
      ...outer.filter((other) => overlap(other, run)).map((other) => other.lane + 1),
    );
    outer.push(run);
  }
  return placed;
}

/** SVG path through the points, corners rounded with `radius` where the sides are long enough. */
function pathThrough(corners: readonly Point[], radius: number, closed: boolean): string {
  const points = corners.filter((p, i) => {
    const previous = corners[i - 1];
    return !previous || Math.hypot(p[0] - previous[0], p[1] - previous[1]) > 0.5;
  });
  const count = points.length;
  const write = (p: Point) => `${round(p[0])},${round(p[1])}`;
  const parts = points.map((p, i) => {
    const command = i === 0 ? "M" : "L";
    if (radius === 0 || (!closed && (i === 0 || i === count - 1))) return command + write(p);
    const before = points[(i - 1 + count) % count] as Point;
    const after = points[(i + 1) % count] as Point;
    const toBefore = Math.hypot(before[0] - p[0], before[1] - p[1]);
    const toAfter = Math.hypot(after[0] - p[0], after[1] - p[1]);
    const r = Math.min(radius, toBefore / 2, toAfter / 2);
    const towards = (other: Point, distance: number): Point =>
      distance === 0
        ? p
        : [p[0] + ((other[0] - p[0]) * r) / distance, p[1] + ((other[1] - p[1]) * r) / distance];
    return `${command}${write(towards(before, toBefore))}Q${write(p)} ${write(towards(after, toAfter))}`;
  });
  return parts.join("") + (closed ? "Z" : "");
}

/** The shapes of all runs on one surface, in drawing order: areas first, lines on top. */
export function tagShapes(
  words: readonly WordBox[],
  runs: readonly PlacedRun[],
  surface: TagSurface,
  options: ShapeOptions,
): TagShape[] {
  const { width, height, em, lineHeight, middle, baseline, rtl } = surface;
  const { first, marginSide = "right", throughGaps = false, underlines = 3 } = options;
  const last = first + words.length - 1;
  const x = (value: number) => (rtl ? width - value : value);
  const goesBefore = (run: TagRun) => run.from < first || (!!options.cutStart && run.from <= first);
  const goesAfter = (run: TagRun) => run.to > last || (!!options.cutEnd && run.to >= last);
  const lineAt = (row: number) =>
    surface.lines?.[row] ?? {
      top: middle + row * lineHeight - lineHeight / 2,
      bottom: middle + row * lineHeight + lineHeight / 2,
      indent: 0,
    };

  const rowsOf = (from: number, to: number, trimEnd: boolean): Row[] => {
    const rows = new Map<number, Row>();
    for (let i = Math.max(from, first); i <= Math.min(to, last); i++) {
      const word = words[i - first] as WordBox;
      const boxes = trimEnd && i === to ? word.trimmed : word.full;
      boxes.forEach((box, part) => {
        // the hyphen of a broken word is not part of its text
        const right =
          part < boxes.length - 1 && !surface.printedHyphens
            ? Math.min(width, box.right + 0.34 * em)
            : box.right;
        const row = rows.get(box.row);
        if (row) {
          row.left = Math.min(row.left, box.left);
          row.right = Math.max(row.right, right);
          return;
        }
        const { top, bottom } = lineAt(box.row);
        rows.set(box.row, {
          row: box.row,
          left: box.left,
          right,
          top,
          bottom,
          base: (top + bottom) / 2 + baseline,
        });
      });
    }
    return [...rows.values()].sort((a, b) => a.row - b.row);
  };

  const line = (
    color: TagColor,
    [x1, y1]: Point,
    [x2, y2]: Point,
    strokeWidth: number,
    dots?: number,
  ): TagShape => ({
    type: "line",
    color,
    x1: round(x(x1)),
    y1: round(y1),
    x2: round(x(x2)),
    y2: round(y2),
    width: round(strokeWidth),
    ...(dots === undefined ? {} : { dots: round(dots) }),
  });
  const path = (
    color: TagColor,
    points: readonly Point[],
    radius: number,
    closed: boolean,
  ): TagShape => ({
    type: "path",
    color,
    d: pathThrough(
      points.map(([px, py]) => [x(px), py] as const),
      radius,
      closed,
    ),
    width: round(LINE_WIDTH * em),
  });

  const shown = runs.filter((run) => run.to >= first && run.from <= last);
  const shapes: TagShape[] = [];

  const backgrounds = shown.filter((run) => run.kind === "background");
  for (const run of backgrounds) shapes.push(...background(run));
  for (const run of shown) {
    if (run.kind === "underline" || run.kind === "dottedUnderline") shapes.push(...underline(run));
    else if (run.kind === "marginLine") shapes.push(...marginLine(run));
    else if (run.kind === "brackets" || run.kind === "quotes") shapes.push(...endMarks(run));
    else if (run.kind === "box" || run.kind === "circle") shapes.push(...outline(run));
  }
  return shapes;

  /** Two backgrounds share the height of the line, the longer one above; a third is not drawn. */
  function background(run: PlacedRun): TagShape[] {
    const areas: TagShape[] = [];
    const placeAt = (word: number) => {
      const here = backgrounds.filter((other) => other.from <= word && word <= other.to);
      const index = here.indexOf(run);
      if (here.length < 2) return "full";
      return index === 0 ? "above" : index === 1 ? "below" : "hidden";
    };
    const end = Math.min(run.to, last);
    let from = Math.max(run.from, first);
    while (from <= end) {
      const place = placeAt(from);
      let to = from;
      while (to < end && placeAt(to + 1) === place) to++;
      if (place !== "hidden") {
        const rows = rowsOf(from, to, to === run.to);
        const next = to < end ? words[to + 1 - first]?.full[0] : undefined;
        rows.forEach((row, n) => {
          const isFirst = n === 0;
          const isLast = n === rows.length - 1;
          let { top, bottom } = row;
          if (throughGaps && isFirst && run.from < first && from === first) top = 0;
          if (throughGaps && isLast && run.to > last && to === last) bottom = height;
          const center = (row.top + row.bottom) / 2;
          if (place === "above") bottom = center;
          if (place === "below") top = center;
          const pad = 0.06 * em;
          const left = row.left - (from === run.from || !isFirst ? pad : 0);
          // the space before a word where another background begins or ends still belongs to this part
          const right =
            isLast && next?.row === row.row
              ? next.left
              : row.right + (to === end || !isLast ? pad : 0);
          areas.push({
            type: "area",
            color: run.color,
            x: round(Math.min(x(left), x(right))),
            y: round(top),
            width: round(right - left),
            // a hair of overlap, else a line of the page shows between two rows
            height: round(bottom - top + 0.4),
          });
        });
      }
      from = to + 1;
    }
    return areas;
  }

  function underline(run: PlacedRun): TagShape[] {
    if (run.lane >= underlines) return [];
    const below = (0.16 + (options.pointed ? 0.1 : 0) + run.lane * 0.135) * em;
    return rowsOf(run.from, run.to, true).map((row) => {
      const y = row.base + below;
      return run.kind === "underline"
        ? line(run.color, [row.left, y], [row.right, y], LINE_WIDTH * em)
        : line(run.color, [row.left + 0.04 * em, y], [row.right, y], 0.095 * em, 0.19 * em);
    });
  }

  function marginLine(run: PlacedRun): TagShape[] {
    const rows = rowsOf(run.from, run.to, false);
    const [top, bottom] = [rows[0], rows.at(-1)];
    if (run.lane >= MARGIN_LINES || !top || !bottom) return [];
    const before = goesBefore(run);
    const after = goesAfter(run);
    const y1 = before && throughGaps ? 0 : top.top + (before ? 0 : 0.08 * em);
    const y2 = after && throughGaps ? height : bottom.bottom - (after ? 0 : 0.08 * em);
    const [gap, next] = options.marginGap ?? [0.34, 0.2];
    const away = (gap + run.lane * next) * em;
    // on the side of the column, not of the script, so not mirrored
    const at = round(marginSide === "left" ? -away : width + away);
    return [
      {
        type: "line",
        color: run.color,
        x1: at,
        y1: round(y1),
        x2: at,
        y2: round(y2),
        width: round(0.1 * em),
      },
    ];
  }

  /** Brackets and quotation marks: in the word space, only at the true beginning and end of the run. */
  function endMarks(run: PlacedRun): TagShape[] {
    const rows = rowsOf(run.from, run.to, false);
    const [start, end] = [rows[0], rows.at(-1)];
    if (!start || !end) return [];
    const away = (0.12 - 0.08 * run.lane) * em;
    const inset = 0.08 * run.lane * em;
    const mark = (row: Row, at: number, inwards: 1 | -1): TagShape[] => {
      if (run.kind === "brackets") {
        const top = row.base - 0.74 * em + inset;
        const bottom = row.base + 0.24 * em - inset;
        const arm = at + inwards * 0.1 * em;
        return [
          path(
            run.color,
            [
              [arm, top],
              [at, top],
              [at, bottom],
              [arm, bottom],
            ],
            0,
            false,
          ),
        ];
      }
      const top = row.base - 0.8 * em + inset;
      return (run.double ? [-0.045, 0.045] : [0]).map((shift) => {
        const center = at + shift * em;
        return line(
          run.color,
          [center + 0.025 * em, top],
          [center - 0.025 * em, top + 0.27 * em],
          0.065 * em,
        );
      });
    };
    return [
      ...(goesBefore(run) ? [] : mark(start, start.left - away, 1)),
      ...(goesAfter(run) ? [] : mark(end, end.right + away, -1)),
    ];
  }

  /** Box and circle: one outline around the shape of the passage, open where the run goes on outside the surface. */
  function outline(run: PlacedRun): TagShape[] {
    const rows = rowsOf(run.from, run.to, false);
    const [start, end] = [rows[0], rows.at(-1)];
    if (!start || !end) return [];
    const before = goesBefore(run);
    const after = goesAfter(run);
    const aside = (0.12 - 0.08 * run.lane) * em;
    const inset = (0.07 + 0.08 * run.lane) * em;
    const radius = (run.kind === "circle" ? 0.55 : 0.04) * em;
    // the start side follows the indent of a line, beside a large chapter number
    const edge = (row: number) => lineAt(row).indent - aside;
    const rightEdge = width + aside;
    const startLeft = before ? edge(start.row) : start.left - aside;
    const endRight = after ? rightEdge : end.right + aside;
    const top = before ? (throughGaps ? 0 : start.top) : start.top + inset;
    const bottom = after ? (throughGaps ? height : end.bottom) : end.bottom - inset;
    const draw = (points: readonly Point[], closed: boolean) =>
      path(run.color, points, radius, closed);

    if (rows.length === 2 && !before && !after && start.left >= end.right) {
      // the two parts do not touch: two shapes, each open towards the line break
      const startBottom = start.bottom - inset;
      const endTop = end.top + inset;
      return [
        draw(
          [
            [rightEdge, top],
            [startLeft, top],
            [startLeft, startBottom],
            [rightEdge, startBottom],
          ],
          false,
        ),
        draw(
          [
            [edge(end.row), endTop],
            [endRight, endTop],
            [endRight, bottom],
            [edge(end.row), bottom],
          ],
          false,
        ),
      ];
    }

    const oneRow = rows.length === 1;
    const beforeEnd = rows.at(-2);
    const second = rows[1];
    // clockwise in reading direction: down the end side, up the start side
    const endSide: Point[] = oneRow
      ? [
          [endRight, top],
          [endRight, bottom],
        ]
      : endRight < rightEdge - 0.5 && beforeEnd
        ? [
            [rightEdge, top],
            [rightEdge, beforeEnd.bottom - inset],
            [endRight, beforeEnd.bottom - inset],
            [endRight, bottom],
          ]
        : [
            [rightEdge, top],
            [rightEdge, bottom],
          ];
    // up the start side: a step where the indent of the lines changes, and to where the passage begins
    let at = oneRow ? startLeft : edge(end.row);
    const startSide: Point[] = [[at, bottom]];
    const step = (to: number, lineTop: number) => {
      if (Math.abs(to - at) <= 0.5) return;
      const y = lineTop + (to > at ? inset : -inset);
      startSide.push([at, y], [to, y]);
      at = to;
    };
    if (second) {
      for (let row = end.row - 1; row >= second.row; row--) step(edge(row), lineAt(row + 1).top);
      step(startLeft, second.top);
    }
    startSide.push([at, top]);
    if (before && after) return [draw(startSide, false), draw(endSide, false)];
    if (after) return [draw([...startSide, ...endSide], false)];
    return [draw([...endSide, ...startSide], !before)];
  }
}
