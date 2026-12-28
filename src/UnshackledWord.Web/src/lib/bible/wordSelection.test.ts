import { describe, expect, it, vi } from "vitest";
import type { ChapterOriginalVerse, VerseWords, WordToken } from "./types";
import { WordSelectionStore } from "./wordSelection";

const word = (id: number, text: string, key?: string, form = "x"): WordToken => ({
  id,
  text,
  senses: key ? [{ key, form }] : [],
});
const verses: VerseWords[] = [
  { verse: 1, words: [word(1, "a", "G1"), word(2, "b", "G2"), word(0, "ohne")] },
  { verse: 2, words: [word(3, "c", "G1", "y"), word(4, "d")] },
];
const create = () => {
  const store = new WordSelectionStore();
  store.setVerses(verses);
  return store;
};
const recent = (store: WordSelectionStore) => store.recent().map((w) => w.key);

describe("WordSelectionStore", () => {
  it("steps over words without a detail into the next verse and stops at the ends", () => {
    const store = create();
    expect(store.neighbour(1)).toBeUndefined();
    store.select("b2");
    expect(store.neighbour(1)).toMatchObject({ key: "b3", verse: 2 });
    store.select("b4");
    expect(store.neighbour(1)).toBeUndefined();
    store.select("b1");
    expect(store.neighbour(-1)).toBeUndefined();
  });

  it("keeps the last three words, also after closing, and never the open one", () => {
    const store = create();
    for (const key of ["b1", "b2", "b3", "b4"]) store.select(key);
    expect(recent(store)).toEqual(["b3", "b2", "b1"]);
    store.select("b2");
    expect(recent(store)).toEqual(["b4", "b3", "b1"]);
    store.close();
    expect(recent(store)).toEqual(["b2", "b4", "b3"]);
    store.select("b4");
    expect(recent(store)).toEqual(["b2", "b3"]);
  });

  it("marks the open word, its phrase and the same Strong's number; hovering marks only while nothing is open", () => {
    const store = create();
    store.hover("b1");
    expect([store.markOf("b1"), store.markOf("b3")]).toEqual(["same", "related"]);
    store.select("b1");
    store.setPhrase("b1", new Set([1, 2]));
    expect(["b1", "b2", "b3", "b4"].map(store.markOf)).toEqual([
      "open",
      "phrase",
      "strongs",
      undefined,
    ]);
    // the detail of a word that is no longer open arrives late
    store.setPhrase("b4", new Set([4]));
    expect(store.markOf("b4")).toBeUndefined();
    store.close();
    expect(store.markOf("b1")).toBe("same");
  });

  it("keeps the open word when the same words load again and drops it with another chapter", () => {
    const store = create();
    const listener = vi.fn();
    store.subscribe(listener);
    store.select("b1");
    store.select("b2");
    store.setVerses(verses.map((v) => ({ ...v })));
    expect(store.selected()?.key).toBe("b2");
    store.setVerses([{ verse: 1, words: [word(9, "z", "G1")] }]);
    expect(store.selected()).toBeUndefined();
    expect(recent(store)).toEqual([]);
    expect(store.markOf("b1")).toBeUndefined();
    expect(listener).toHaveBeenCalledTimes(4);
  });

  describe("with the original words of the chapter", () => {
    const links = (pairs: [number, number][]): ChapterOriginalVerse[] => [
      {
        verse: 1,
        words: [
          { id: 11, position: 1, original: "Α", strongs: "G1" },
          { id: 12, position: 2, original: "Β", strongs: "G2" },
        ],
        links: pairs.map(([germanId, originalId]) => ({ germanId, originalId })),
      },
    ];

    it("knows the first German word of an original word, and none without a mapping", () => {
      const store = create();
      store.setLinks(
        links([
          [2, 11],
          [1, 11],
        ]),
        true,
      );
      expect(store.germanKeyOf(11)).toBe("b1");
      expect(store.germanKeyOf(12)).toBeUndefined();
      store.setLinks(undefined, false);
      expect(store.germanKeyOf(11)).toBeUndefined();
    });

    it("marks the original words of the open word and the hovered ones", () => {
      const store = create();
      store.setLinks(
        links([
          [1, 11],
          [2, 12],
        ]),
        true,
      );
      store.select("b1");
      store.hoverOriginals([12]);
      expect(store.markOfOriginal(11)).toBe("open");
      expect(store.markOfOriginal(12)).toBe("linked");
      expect(store.markOf("b1")).toBe("open");
      expect(store.markOf("b2")).toBe("linked");
      store.hoverOriginals([]);
      store.close();
      expect(store.markOfOriginal(11)).toBeUndefined();
      expect(store.markOf("b2")).toBeUndefined();
    });

    it("follows a hovered German word only when asked to", () => {
      const store = create();
      store.setLinks(links([[1, 11]]), false);
      store.hover("b1");
      expect(store.markOfOriginal(11)).toBeUndefined();
      store.setLinks(links([[1, 11]]), true);
      expect(store.markOfOriginal(11)).toBe("linked");
    });

    it("maps a revised word only while it is translated from the same Strong's number", () => {
      const store = new WordSelectionStore();
      store.setVerses([
        {
          verse: 1,
          words: [
            { ...word(1, "neu", "G1"), revisionWordId: 101 },
            { ...word(2, "anders", "G9"), revisionWordId: 102 },
          ],
        },
      ]);
      store.setLinks(
        links([
          [1, 11],
          [2, 12],
        ]),
        true,
      );
      expect(store.germanKeyOf(11)).toBe("r101");
      expect(store.germanKeyOf(12)).toBeUndefined();
    });

    it("marks the Septuagint words of the open and the hovered German word, also without the Grundtext", () => {
      const store = create();
      store.setLinks(
        links([
          [1, 11],
          [2, 12],
        ]),
        false,
      );
      store.hover("b1");
      expect(store.markOfLxx(51)).toBeUndefined();
      store.setLxxLinks(
        new Map([
          [11, [51, 52]],
          [12, [53]],
        ]),
      );
      expect([51, 52, 53].map(store.markOfLxx)).toEqual(["linked", "linked", undefined]);
      expect(store.markOfOriginal(11)).toBeUndefined();
      store.select("b1");
      store.hoverOriginals([12]);
      expect([51, 52, 53].map(store.markOfLxx)).toEqual(["open", "open", "linked"]);
      store.setLxxLinks(undefined);
      expect(store.markOfLxx(51)).toBeUndefined();
    });
  });
});
