import { describe, expect, it } from "vitest";
import { clickWord, editorVerses, selectedWords, tagRange, verseSelection } from "./speakerDraft";
import type { ChapterOriginalVerse } from "./types";

const original = (verse: number, ids: [number, number][]): ChapterOriginalVerse => ({
  verse,
  words: ids.map(([id, position]) => ({ id, position, original: `w${id}` })),
  links: [{ germanId: 100 + verse, originalId: ids[0]?.[0] ?? 0 }],
});
const verses = editorVerses(
  [
    original(1, [
      [1, 1],
      [2, 2],
    ]),
    original(2, [
      [3, 1],
      [4, 1],
      [5, 2],
    ]),
  ],
  [{ verse: 1, words: [{ id: 101, text: "Wort", senses: [] }] }],
);
const chapter = { bibleBookId: 1, chapter: 3, level: 200 };

describe("editorVerses", () => {
  it("numbers the words of a shared position and glosses linked words", () => {
    expect(verses.get(2)?.map((w) => w.occurrence)).toEqual([0, 1, undefined]);
    expect(verses.get(1)?.map((w) => w.gloss)).toEqual(["Wort", ""]);
  });
});

describe("clickWord", () => {
  const a = { verse: 1, index: 1 };
  const b = { verse: 2, index: 1 };

  it("takes the first word, then the last, and starts anew with the third", () => {
    const one = clickWord({}, a);
    const two = clickWord(one, b);
    expect(two).toEqual({ first: a, last: b });
    expect(clickWord(two, { verse: 2, index: 2 })).toEqual({ first: { verse: 2, index: 2 } });
  });

  it("orders a selection clicked backwards, across verses", () => {
    expect(clickWord(clickWord({}, b), a)).toEqual({ first: a, last: b });
  });

  it("gives every verse its own part and the words in reading order", () => {
    const selection = { first: a, last: b };
    expect(verseSelection(selection, 1, 2)).toEqual({ from: 1, to: 1, start: 1, end: -1 });
    expect(verseSelection(selection, 2, 3)).toEqual({ from: 0, to: 1, start: -1, end: 1 });
    expect(selectedWords(selection, verses).map((w) => w.id)).toEqual([2, 3, 4]);
  });
});

describe("tagRange", () => {
  it("is undefined until both ends are chosen", () => {
    expect(tagRange({ first: { verse: 1, index: 0 } }, verses, chapter)).toBeUndefined();
  });

  it("sends the occurrence only for a shared position, and the version only if there is one", () => {
    const selection = { first: { verse: 1, index: 0 }, last: { verse: 2, index: 1 } };
    expect(tagRange(selection, verses, chapter)).toStrictEqual({
      ...chapter,
      from: { verse: 1, position: 1 },
      to: { verse: 2, position: 1, occurrence: 1 },
    });
    expect(tagRange(selection, verses, { ...chapter, tagVersion: "v1" })?.tagVersion).toBe("v1");
  });
});
