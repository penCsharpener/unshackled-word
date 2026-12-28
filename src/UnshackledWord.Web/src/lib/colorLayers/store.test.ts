import { describe, expect, it, vi } from "vitest";
import type { VerseWords } from "@/lib/bible/types";
import { ColorTagStore, chapterRuns } from "./store";
import type { ColorStyle, ColorTag } from "./types";

const verse = (number: number, ids: number[]): VerseWords => ({
  verse: number,
  words: ids.map((id, index) => ({ id, text: `w${id}`, senses: [], position: index + 1 })),
});
/** Words 0–2 in verse 1, 3–5 in verse 2. */
const verses = [verse(1, [1, 2, 3]), verse(2, [4, 5, 6])];

const style = (id: number, over: Partial<ColorStyle>): ColorStyle => ({
  id,
  name: `s${id}`,
  sortOrder: id,
  spanCount: 0,
  bulkTagCount: 0,
  quotesDouble: false,
  bold: false,
  italic: false,
  ...over,
});
const tag = (id: string, styleId: number, german: [number, number, number][]): ColorTag => ({
  id,
  styleId,
  german: german.map(([v, from, to]) => ({ verse: v, from, to })),
  original: [],
});

const styles = [
  style(1, { background: "pink", box: "blue" }),
  style(2, { background: "yellow", bold: true }),
  style(3, { underline: "green", circle: "red", italic: true }),
];

const runsOf = (tags: ColorTag[]) =>
  chapterRuns({ verses, tags, styles }).runs.map(({ kind, from, to }) => `${kind} ${from}-${to}`);

describe("chapterRuns", () => {
  it("makes one run of a tag set by hand, over two verses", () => {
    expect(
      runsOf([
        tag("s1", 1, [
          [1, 2, 3],
          [2, 1, 1],
        ]),
      ]).sort(),
    ).toEqual(["background 1-3", "box 1-3"]);
  });

  it("lets a reader tag win over a rule, per kind of mark", () => {
    // the rule comes first in the list and still gives way
    expect(runsOf([tag("b1", 1, [[1, 1, 3]]), tag("s1", 2, [[1, 2, 2]])]).sort()).toEqual([
      "background 0-0",
      "background 1-1",
      "background 2-2",
      "box 0-2",
    ]);
    // a background by hand keeps the underline of the rule
    expect(runsOf([tag("s1", 2, [[1, 1, 1]]), tag("b1", 3, [[1, 1, 1]])]).sort()).toEqual([
      "background 0-0",
      "circle 0-0",
      "underline 0-0",
    ]);
  });

  it("gives a kind of mark to the first of two rules", () => {
    const found = chapterRuns({
      verses,
      tags: [tag("b2", 2, [[1, 1, 1]]), tag("b1", 1, [[1, 1, 2]])],
      styles,
    }).runs.map(({ kind, color, from, to }) => `${kind} ${color} ${from}-${to}`);
    expect(found.sort()).toEqual(["background pink 1-1", "background yellow 0-0", "box blue 0-1"]);
  });

  it("keeps every hit of a rule apart, except backgrounds and underlines of one style", () => {
    const hits = [tag("b1", 3, [[1, 1, 1]]), tag("b1", 3, [[1, 2, 2]]), tag("b2", 3, [[1, 3, 3]])];
    expect(runsOf(hits).sort()).toEqual([
      "circle 0-0",
      "circle 1-1",
      "circle 2-2",
      "underline 0-2",
    ]);
  });

  it("puts the longer run first and gives the letters their classes", () => {
    const { runs, letters } = chapterRuns({
      verses,
      tags: [tag("s1", 3, [[1, 1, 1]]), tag("s2", 2, [[1, 1, 3]]), tag("s3", 3, [[1, 1, 3]])],
      styles,
    });
    expect(runs.filter((r) => r.kind === "underline").map((r) => [r.to, r.lane])).toEqual([
      [2, 0],
      [0, 1],
    ]);
    expect(letters.get("b1")).toBe("tag-bold tag-italic");
    expect(letters.get("b4")).toBeUndefined();
  });
});

describe("ColorTagStore", () => {
  it("keeps the surface of a verse that looks the same", () => {
    const store = new ColorTagStore();
    const listener = vi.fn();
    store.subscribe(listener);
    const first = tag("s1", 1, [[1, 1, 2]]);
    store.set({ verses, tags: [first], styles });
    const before = store.surfaceOf(1);
    expect(before?.first).toBe(0);
    expect(store.surfaceOf(2)).toBeUndefined();

    store.set({ verses, tags: [first, tag("s2", 2, [[2, 1, 1]])], styles });
    expect(store.surfaceOf(1)).toBe(before);
    expect(store.surfaceOf(2)?.first).toBe(3);
    expect(store.lettersOf("b4")).toBe("tag-bold");

    store.set(undefined);
    expect(store.surfaceOf(1)).toBeUndefined();
    expect(store.lettersOf("b4")).toBe("");
    expect(listener).toHaveBeenCalledTimes(3);
  });
});
