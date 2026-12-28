import { describe, expect, it } from "vitest";
import { OriginalTagStore, originalPlaces, originalRuns } from "./originalTags";
import type { ColorStyle, ColorTag } from "./types";

const styles: ColorStyle[] = [
  { id: 1, name: "a", bold: false, italic: false, quotesDouble: false, background: "yellow" },
  { id: 2, name: "b", bold: true, italic: false, quotesDouble: false, brackets: "red" },
] as ColorStyle[];

const tag = (id: string, styleId: number, extra: Partial<ColorTag>): ColorTag => ({
  id,
  styleId,
  german: [],
  original: [],
  ...extra,
});

/** Positions 1, 2, 2 (shared), 3 of verse 1, then position 1 of verse 2. */
const places = originalPlaces([
  {
    verse: 1,
    links: [],
    words: [10, 11, 12, 13].map((id, i) => ({
      id,
      position: [1, 2, 2, 3][i] as number,
      original: "א",
    })),
  },
  { verse: 2, links: [], words: [{ id: 20, position: 1, original: "ב" }] },
]);
const wordsOf = (ids: number[]) =>
  ids.map((id) => ({
    chapter: 1,
    verse: places.get(id)?.verse ?? 1,
    places: [places.get(id)].flatMap((p) => p ?? []),
  }));
const all = wordsOf([10, 11, 12, 13, 20]);
const chapter = (tags: ColorTag[]) => () => ({ tags, styles });

describe("originalRuns", () => {
  it("counts the occurrence of words sharing a position", () => {
    expect(places.get(12)).toEqual({ verse: 1, position: 2, occurrence: 1 });
  });

  it("draws one run over the words of a range, across verses", () => {
    const tags = [
      tag("s1", 1, {
        original: [
          { verse: 1, from: 3, to: 3 },
          { verse: 2, from: 1, to: 1 },
        ],
      }),
    ];
    const { runs } = originalRuns(all, chapter(tags));
    expect(runs.map(({ from, to }) => [from, to])).toEqual([[3, 4]]);
  });

  it("takes only the named word of a shared position, and bold as letters", () => {
    const tags = [tag("s1", 2, { originalShared: [{ verse: 1, position: 2, occurrence: 1 }] })];
    const { runs, letters } = originalRuns(all, chapter(tags));
    expect(runs.map(({ from, to }) => [from, to])).toEqual([[2, 2]]);
    expect([...letters]).toEqual([[2, "tag-bold"]]);
  });

  it("gives a Septuagint word the tags of its Hebrew words, in the column's own indexes", () => {
    const words = [
      { chapter: 2, verse: 1, places: [] },
      { chapter: 1, verse: 1, places: wordsOf([10])[0]?.places ?? [] },
    ];
    const tags = [tag("b1", 1, { original: [{ verse: 1, from: 1, to: 1 }] })];
    const { runs } = originalRuns(words, (c) => (c === 1 ? { tags, styles } : undefined));
    expect(runs.map(({ from, to }) => [from, to])).toEqual([[1, 1]]);
  });
});

it("gives a Septuagint word only the tags that cover all its Hebrew words", () => {
  const places = (ids: number[]) => ids.flatMap((id) => wordsOf([id])[0]?.places ?? []);
  const words = [
    { chapter: 1, verse: 1, places: places([10, 13]) },
    { chapter: 1, verse: 1, places: places([10]) },
  ];
  const one = tag("s1", 1, { original: [{ verse: 1, from: 1, to: 1 }] });
  expect(originalRuns(words, chapter([one])).runs.map(({ from, to }) => [from, to])).toEqual([
    [1, 1],
  ]);
  const both = tag("s2", 1, {
    original: [
      { verse: 1, from: 1, to: 1 },
      { verse: 1, from: 3, to: 3 },
    ],
  });
  expect(originalRuns(words, chapter([both])).runs.some(({ from }) => from === 0)).toBe(true);
});

it("keeps the object of a chapter whose tags did not change", () => {
  const store = new OriginalTagStore();
  const tags = [tag("s1", 1, { original: [{ verse: 1, from: 1, to: 1 }] })];
  store.set([{ chapter: 1, tags, styles }]);
  const first = store.of(1);
  store.set([{ chapter: 1, tags: [...tags], styles }]);
  expect(store.of(1)).toBe(first);
  store.set([]);
  expect(store.of(1)).toBeUndefined();
});
