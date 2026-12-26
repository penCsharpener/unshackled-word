import { describe, expect, it } from "vitest";
import {
  chapterSpeakerColors,
  mergeLegendEntries,
  SpeakerStore,
  speakerLegendEntries,
  wordSpeaker,
} from "./speakers";
import type { GetSpeakerChapterResponse } from "./types";

const speaker = (id: number, key: string, colorRank?: number) => ({
  id,
  key,
  nameDe: `${key}-de`,
  nameEn: `${key}-en`,
  colorRank,
});
const range = (speakerId: number, alternatives?: number[]) => ({
  verse: 1,
  from: speakerId,
  to: speakerId,
  speakerId,
  alternatives,
  origin: "source" as const,
});

/** 9 is only named as alternative and has the better rank of the two with colour 2. */
const data: GetSpeakerChapterResponse = {
  bibleBookId: 40,
  chapter: 22,
  speakers: [speaker(1, "jesus"), speaker(2, "sadducees", 9), speaker(9, "god", 1)],
  german: [range(1, [9]), range(2)],
  original: [],
};

describe("speakers of a chapter", () => {
  it("gives a speaker who is only an alternative no colour and takes none away", () => {
    expect(Object.fromEntries(chapterSpeakerColors(data))).toEqual({ 1: "jesus", 2: "2" });
  });

  it("lists the speakers of the text in the language, or only Jesus", () => {
    expect(speakerLegendEntries(data, false, "de")).toEqual([
      { key: "jesus", name: "jesus-de", color: "jesus" },
      { key: "sadducees", name: "sadducees-de", color: "2" },
    ]);
    expect(speakerLegendEntries(data, true, "en")).toEqual([
      { key: "jesus", name: "jesus-en", color: "jesus" },
    ]);
  });
});

describe("speakers of two chapters", () => {
  it("adds a chapter number where a colour differs or belongs to two speakers", () => {
    const entry = (key: string, color: "1" | "2" | "3" | "none") => ({ key, name: key, color });
    expect(
      mergeLegendEntries([
        { chapter: 21, entries: [entry("a", "1"), entry("b", "2"), entry("c", "none")] },
        { chapter: 22, entries: [entry("d", "1"), entry("b", "3"), entry("e", "none")] },
      ]).map((e) => [e.key, e.color, e.chapter]),
    ).toEqual([
      ["a", "1", 21],
      ["b", "2", 21],
      ["c", "none", undefined],
      ["d", "1", 22],
      ["b", "3", 22],
      ["e", "none", undefined],
    ]);
  });
});

describe("speaker of one word", () => {
  it("shows the dot only when the text shows the colour, and nothing outside a speech", () => {
    expect(wordSpeaker(data, 1, 1, "all", "de")).toEqual({
      name: "jesus-de",
      color: "jesus",
      alternatives: ["god-de"],
    });
    expect(wordSpeaker(data, 1, 2, "jesus", "de")?.color).toBeUndefined();
    expect(wordSpeaker(data, 1, 2, "off", "en")).toEqual({
      name: "sadducees-en",
      color: undefined,
      alternatives: [],
    });
    expect(wordSpeaker(data, 1, 7, "all", "de")).toBeUndefined();
  });
});

describe("SpeakerStore", () => {
  it("colours German and original words per chapter", () => {
    const store = new SpeakerStore();
    const original = { id: 77, position: 2, original: "x" };
    store.set([
      {
        verses: [{ verse: 1, words: [{ id: 5, text: "a", senses: [], position: 2 }] }],
        originals: new Map([[1, { verse: 1, words: [original], links: [] }]]),
        data: { ...data, original: [range(2)] },
      },
    ]);
    expect([store.colorOf("b5"), store.colorOf("o77")]).toEqual(["2", "2"]);
    store.set([]);
    expect(store.colorOf("b5")).toBeUndefined();
  });
});
