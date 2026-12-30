import { describe, expect, it } from "vitest";
import type { ChapterWord } from "@/lib/bible/types";
import { chapterTexts, germanKeyVerses, isInRule, rootKeys, toggleKeys } from "./chapterKeys";

const row = (
  position: number,
  wordInContext: string,
  strongs?: string,
  grammaticalKey?: string,
): ChapterWord => ({
  id: position,
  verse: 1,
  positionInVerse: position,
  wordInContext,
  strongs,
  grammaticalKey,
});

describe("rootKeys", () => {
  it("names the numbers as a rule does", () => {
    expect(rootKeys("H0853_B")).toEqual(["H0853"]);
    expect(rootKeys("H0430G_A")).toEqual(["H0430G"]);
    expect(rootKeys("H5104G, H6578")).toEqual(["H5104G", "H6578"]);
    expect(rootKeys("H9009/{H4397H}")).toEqual(["H4397H"]);
    expect(rootKeys(undefined)).toEqual([]);
    expect(rootKeys("?")).toEqual([]);
  });
});

describe("toggleKeys", () => {
  it("adds what is missing and takes a fully named word out", () => {
    expect(toggleKeys(["G0025"], ["G0025", "G2316"])).toEqual(["G0025", "G2316"]);
    expect(toggleKeys(["G0025", "G2316", "G0444"], ["G0025", "G2316"])).toEqual(["G0444"]);
  });

  it("treats a rule number without a letter as all letters", () => {
    expect(isInRule(["H0430"], ["H0430G"])).toBe(true);
    expect(isInRule(["H0430G"], ["H0430"])).toBe(false);
    expect(isInRule(["H0043"], ["H0430"])).toBe(false);
    expect(toggleKeys(["H0430"], ["H0430G"])).toEqual([]);
  });

  it("never marks a word without a number", () => {
    expect(isInRule(["H0430"], [])).toBe(false);
  });
});

describe("germanKeyVerses", () => {
  it("leaves function words out where a German word stands for several source words", () => {
    const [verse] = germanKeyVerses([
      row(1, "das", "H0834A_A", "HTr"),
      row(1, "das", "H0776G", "HNcfsa"),
      row(1, "das", "H2100G", "HVqrfsc"),
      row(2, "im", "G1722", "PREP"),
      row(2, "im", "G3588", "T-DSN"),
      row(3, "der", "G3588", "T-NSM"),
      row(4, "ein"),
    ]);
    expect(verse?.words.map((word) => word.keys)).toEqual([
      ["H0776G", "H2100G"],
      ["G1722", "G3588"],
      ["G3588"],
      [],
    ]);
  });
});

it("offers the Septuagint for the Old Testament only", () => {
  expect(chapterTexts(1)).toContain("lxx");
  expect(chapterTexts(43)).toEqual(["german", "original"]);
});
