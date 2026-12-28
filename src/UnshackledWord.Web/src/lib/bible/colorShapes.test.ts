import { describe, expect, it } from "vitest";
import {
  type LineBox,
  placeRuns,
  type ShapeOptions,
  type TagRun,
  type TagShape,
  type TagSurface,
  tagShapes,
  type WordBox,
} from "./colorShapes";

// Lines of 100 px with words of 20 px and spaces of 5 px: words 0-3, 4-7, 8-11, ...; em 10 px, line height 20 px.
const surface = (rows: number, over: Partial<TagSurface> = {}): TagSurface => ({
  width: 100,
  height: rows * 20,
  em: 10,
  lineHeight: 20,
  middle: 10,
  baseline: 3,
  rtl: false,
  ...over,
});
const text = (count: number): WordBox[] =>
  Array.from({ length: count }, (_, i) => {
    const box = { row: Math.floor(i / 4), left: (i % 4) * 25, right: (i % 4) * 25 + 20 };
    return { full: [box], trimmed: [box] };
  });
const run = (
  kind: TagRun["kind"],
  from: number,
  to: number,
  over: Partial<TagRun> = {},
): TagRun => ({
  kind,
  color: "green",
  from,
  to,
  order: 0,
  ...over,
});
const draw = (
  words: WordBox[],
  runs: TagRun[],
  options: Partial<ShapeOptions> = {},
  over: Partial<TagSurface> = {},
) =>
  tagShapes(words, placeRuns(runs), surface(Math.ceil(words.length / 4), over), {
    first: 0,
    ...options,
  });

type Of<T extends TagShape["type"]> = Extract<TagShape, { type: T }>;
const only = <T extends TagShape["type"]>(shapes: TagShape[], type: T) => {
  expect(shapes.every((shape) => shape.type === type)).toBe(true);
  return shapes as Of<T>[];
};
/** Corners of a path; the ones of a rounded path are its control points. */
const corners = (d: string) =>
  [
    ...(d.includes("Q")
      ? d.matchAll(/Q([-\d.]+),([-\d.]+)/g)
      : d.matchAll(/[ML]([-\d.]+),([-\d.]+)/g)),
  ].map((m) => [Number(m[1]), Number(m[2])]);

describe("placeRuns", () => {
  const lanes = (runs: TagRun[], verseOf?: (word: number) => number) =>
    placeRuns(runs, verseOf).map(({ from, to, lane }) => [from, to, lane]);

  it("puts the longer underline nearest to the letters, at equal length the older one", () => {
    expect(
      lanes([
        run("underline", 3, 4, { order: 1 }),
        run("dottedUnderline", 0, 9, { order: 3 }),
        run("underline", 3, 4, { order: 2 }),
      ]),
    ).toEqual([
      [0, 9, 0],
      [3, 4, 1],
      [3, 4, 2],
    ]);
  });

  it("uses a lane again where underlines do not meet", () => {
    expect(lanes([run("underline", 0, 5), run("underline", 6, 8), run("underline", 4, 7)])).toEqual(
      [
        [0, 5, 0],
        [4, 7, 1],
        [6, 8, 0],
      ],
    );
  });

  it("sets margin lines of one verse beside each other even without a common word", () => {
    const runs = [run("marginLine", 0, 2, { order: 1 }), run("marginLine", 4, 5, { order: 2 })];
    expect(lanes(runs).map(([, , lane]) => lane)).toEqual([0, 1]);
    expect(lanes(runs, (word) => (word < 4 ? 1 : 2)).map(([, , lane]) => lane)).toEqual([0, 0]);
  });

  it("nests outlines of all kinds, the longest outside", () => {
    expect(
      lanes([run("circle", 4, 5), run("box", 0, 9), run("brackets", 3, 6), run("quotes", 8, 9)]),
    ).toEqual([
      [0, 9, 0],
      [3, 6, 1],
      [8, 9, 1],
      [4, 5, 2],
    ]);
  });
});

describe("backgrounds", () => {
  it("fills spaces and every line without a gap between them", () => {
    const areas = only(draw(text(12), [run("background", 2, 9)]), "area");
    expect(areas).toHaveLength(3);
    const [a, b, c] = areas as [Of<"area">, Of<"area">, Of<"area">];
    expect([a.x, a.width]).toEqual([49.4, 46.2]);
    expect([b.x, b.width]).toEqual([-0.6, 96.2]);
    expect([c.x, c.width]).toEqual([-0.6, 46.2]);
    expect(a.y + a.height).toBeGreaterThanOrEqual(b.y);
    expect(b.y + b.height).toBeGreaterThanOrEqual(c.y);
  });

  it("shares the height between two, the longer above, and leaves out a third", () => {
    const areas = only(
      draw(text(4), [
        run("background", 0, 3, { color: "blue" }),
        run("background", 1, 2, { color: "yellow" }),
        run("background", 2, 2, { color: "pink" }),
      ]),
      "area",
    );
    expect(areas.some((area) => area.color === "pink")).toBe(false);
    const yellow = areas.filter((area) => area.color === "yellow");
    expect(yellow.every((area) => area.y === 10)).toBe(true);
    const blue = areas.filter((area) => area.color === "blue");
    expect(blue.map((area) => area.height)).toEqual([20.4, 10.4, 20.4]);
    // no hole in a space
    expect((blue[0] as Of<"area">).x + (blue[0] as Of<"area">).width).toBe(25);
  });

  it("goes through the gap to the next verse only if told to", () => {
    const words = text(4);
    const [open] = only(draw(words, [run("background", 0, 8)], {}, { height: 30 }), "area");
    expect(open?.height).toBe(20.4);
    const [through] = only(
      draw(words, [run("background", 0, 8)], { throughGaps: true }, { height: 30 }),
      "area",
    );
    expect(through?.height).toBe(30.4);
  });
});

describe("underlines", () => {
  it("runs through the spaces on every line and ends before the punctuation", () => {
    const words = text(6);
    const cut: LineBox = { row: 1, left: 25, right: 41 };
    words[5] = { ...(words[5] as WordBox), trimmed: [cut] };
    const lines = only(draw(words, [run("underline", 1, 5)]), "line");
    expect(lines.map(({ x1, x2 }) => [x1, x2])).toEqual([
      [25, 95],
      [0, 41],
    ]);
    expect(lines[0]?.dots).toBeUndefined();
    expect(only(draw(words, [run("dottedUnderline", 1, 2)]), "line")[0]?.dots).toBe(1.9);
  });

  it("draws three lanes in the text and two in the book, lower in Hebrew", () => {
    const runs = [0, 1, 2, 3].map((order) => run("underline", 0, 1, { order }));
    const three = only(draw(text(2), runs), "line");
    expect(three).toHaveLength(3);
    expect(new Set(three.map((line) => line.y1)).size).toBe(3);
    expect(draw(text(2), runs, { underlines: 2 })).toHaveLength(2);
    const [low] = only(draw(text(2), runs, { pointed: true }), "line");
    expect(low?.y1).toBeGreaterThan(three[0]?.y1 as number);
  });

  it("is mirrored right to left", () => {
    const [line] = only(draw(text(4), [run("underline", 0, 1)], {}, { rtl: true }), "line");
    expect([line?.x1, line?.x2]).toEqual([100, 55]);
  });
});

describe("brackets and quotation marks", () => {
  it("stand in the space at the true beginning and end only", () => {
    const paths = only(draw(text(12), [run("brackets", 2, 9)]), "path");
    expect(paths).toHaveLength(2);
    expect(corners((paths[0] as Of<"path">).d)[1]?.[0]).toBe(48.8);
    expect(corners((paths[1] as Of<"path">).d)[1]?.[0]).toBe(46.2);
    // the run begins on the surface before and ends on the one after
    expect(draw(text(4), [run("brackets", 2, 9)], { first: 4 })).toHaveLength(0);
    expect(draw(text(4), [run("quotes", 5, 9)], { first: 4 })).toHaveLength(1);
  });

  it("draws one or two strokes on each side", () => {
    expect(only(draw(text(4), [run("quotes", 1, 2)]), "line")).toHaveLength(2);
    expect(only(draw(text(4), [run("quotes", 1, 2, { double: true })]), "line")).toHaveLength(4);
  });
});

describe("margin line", () => {
  it("is one line beside all lines of the run, on the side of the column", () => {
    const [right, ...more] = only(draw(text(12), [run("marginLine", 2, 9)]), "line");
    expect(more).toHaveLength(0);
    expect(right).toMatchObject({ x1: 103.4, x2: 103.4, y1: 0.8, y2: 59.2 });
    const left = draw(text(4), [run("marginLine", 0, 1)], { marginSide: "left" }, { rtl: true });
    expect(left[0]).toMatchObject({ x1: -3.4 });
  });

  it("draws at most three", () => {
    const runs = [0, 1, 2, 3].map((order) => run("marginLine", 0, 1, { order }));
    expect(draw(text(4), runs)).toHaveLength(3);
  });
});

describe("box and circle", () => {
  const outline = (words: number, from: number, to: number, first = 0, throughGaps = false) =>
    only(draw(text(words), [run("box", from, to)], { first, throughGaps }), "path").map(
      ({ d }) => ({ closed: d.endsWith("Z"), corners: corners(d) }),
    );

  it("is a rectangle on one line", () => {
    const [box, ...more] = outline(4, 1, 2);
    expect(more).toHaveLength(0);
    expect(box?.closed).toBe(true);
    expect(box?.corners).toHaveLength(4);
  });

  it("is one stepped outline with eight corners from the middle of a line to the middle of the third", () => {
    const [box, ...more] = outline(12, 2, 9);
    expect(more).toHaveLength(0);
    expect(box?.closed).toBe(true);
    expect(box?.corners).toEqual([
      [101.2, 0.7],
      [101.2, 39.3],
      [46.2, 39.3],
      [46.2, 59.3],
      [-1.2, 59.3],
      [-1.2, 20.7],
      [48.8, 20.7],
      [48.8, 0.7],
    ]);
  });

  it("splits two lines whose parts do not overlap, each open towards the break", () => {
    const parts = outline(8, 3, 4);
    expect(parts.map((part) => part.closed)).toEqual([false, false]);
    // two lines that overlap stay one shape
    expect(outline(8, 1, 6)).toHaveLength(1);
  });

  it("has no bottom line where the run goes on, no top line where it began before", () => {
    const [start] = outline(8, 2, 20);
    expect(start?.closed).toBe(false);
    const ys = draw(text(8), [run("box", 2, 20)]);
    const d = (ys[0] as Of<"path">).d;
    expect(d.startsWith("M-1.2,40")).toBe(true);
    expect(d.endsWith("L101.2,40")).toBe(true);
    const end = (draw(text(8), [run("box", 2, 13)], { first: 8 })[0] as Of<"path">).d;
    expect(end.startsWith("M101.2,0")).toBe(true);
    expect(end.endsWith("L-1.2,0")).toBe(true);
  });

  it("has only two side lines in the middle of a passage", () => {
    const sides = draw(text(8), [run("box", 0, 30)], { first: 8 }) as Of<"path">[];
    expect(sides.map((side) => side.d)).toEqual(["M-1.2,40L-1.2,0", "M101.2,0L101.2,40"]);
  });

  it("rounds a circle more than a box", () => {
    const d = (kind: "box" | "circle") => (draw(text(4), [run(kind, 1, 2)])[0] as Of<"path">).d;
    expect(d("circle")).not.toBe(d("box"));
    expect(corners(d("circle"))).toEqual(corners(d("box")));
  });

  it("draws an inner outline 0.08 em smaller", () => {
    const [outer, inner] = only(draw(text(4), [run("box", 0, 3), run("circle", 0, 2)]), "path").map(
      ({ d }) => corners(d),
    );
    expect(outer?.at(-1)).toEqual([-1.2, 0.7]);
    expect(inner?.at(-1)).toEqual([-0.4, 1.5]);
  });
});

it("draws nothing for runs of other surfaces", () => {
  expect(draw(text(4), [run("box", 8, 9), run("underline", 0, 3)], { first: 4 })).toEqual([]);
});

describe("tagShapes on a book column", () => {
  const paths = (run_: TagRun, options: Partial<ShapeOptions>, over: Partial<TagSurface> = {}) =>
    only(draw(text(12), [run_], options, over), "path").map((shape) => shape.d);
  const boxes = (run_: TagRun, options: Partial<ShapeOptions>, over: Partial<TagSurface> = {}) =>
    paths(run_, options, over).map(corners);
  /** y of the two loose ends of an open path. */
  const ends = (d = "") => {
    const points = [...d.matchAll(/[ML ]([-\d.]+),([-\d.]+)/g)].map((m) => Number(m[2]));
    expect(d.endsWith("Z")).toBe(false);
    return [points[0], points.at(-1)];
  };
  const ys = (points: number[][]) => points.map(([, y]) => y as number);

  it("draws no bottom line when the last word goes on in the next column, and no top line after it", () => {
    expect(ends(paths(run("box", 5, 11), { cutEnd: true })[0])).toEqual([60, 60]);
    expect(ends(paths(run("box", 0, 6), { cutStart: true })[0])).toEqual([0, 0]);
    expect(paths(run("box", 0, 11), { cutStart: true, cutEnd: true })).toHaveLength(2);
  });

  it("takes the place of the lines and follows their indent beside a chapter number", () => {
    const lines = [
      { top: 0, bottom: 20, indent: 30 },
      { top: 20, bottom: 40, indent: 30 },
      { top: 50, bottom: 70, indent: 0 },
    ];
    const [outline] = boxes(run("box", 1, 11), {}, { lines });
    const xs = (outline ?? []).map(([x]) => x as number);
    // left edge below the number, beside it the indent, and no line between the rows
    expect(Math.min(...xs)).toBeCloseTo(-1.2);
    expect(xs).toContain(28.8);
    expect(Math.max(...ys(outline ?? []))).toBeGreaterThan(60);
  });

  it("keeps the margin line at the given distance on the side of the column", () => {
    const [left] = only(
      draw(text(4), [run("marginLine", 0, 3)], { marginSide: "left", marginGap: [0.16, 0.17] }),
      "line",
    );
    expect(left?.x1).toBeCloseTo(-1.6);
  });
});
