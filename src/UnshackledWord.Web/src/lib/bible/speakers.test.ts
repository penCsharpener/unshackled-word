import { describe, expect, it } from "vitest";
import { chapterSpeakerColors, speakerLegendEntries } from "./speakers";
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
