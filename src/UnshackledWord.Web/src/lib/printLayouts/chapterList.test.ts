import { describe, expect, it } from "vitest";
import { chaptersOf, withChapter } from "@/lib/bible/chapterRanges";
import type { BibleStructureBook } from "@/lib/bible/types";
import { formatChapterList, parseChapterList } from "./chapterList";

const book = (
  id: number,
  names: [string, string, string, string],
  chapters: number,
): BibleStructureBook => ({
  id,
  testament: "ot",
  nameDe: names[0],
  nameEn: names[1],
  abbreviationDe: names[2],
  abbreviationEn: names[3],
  versesPerChapter: new Array(chapters).fill(10),
});
const books = [
  book(1, ["1. Mose", "Genesis", "1Mo", "Gen"], 50),
  book(2, ["2. Mose", "Exodus", "2Mo", "Exo"], 40),
  book(19, ["Psalmen", "Psalms", "Ps", "Psa"], 150),
  book(20, ["Sprüche", "Proverbs", "Spr", "Pro"], 31),
  book(65, ["Judas", "Jude", "Jud", "Jud"], 1),
];

describe("chapter list of an edition", () => {
  it.each([
    ["", ""],
    ["Ps", "19001-19150"],
    ["Ps; Spr 10–29", "19001-19150 20010-20029"],
    ["spr 31, 10-12, 11 ; 2. Mose 15", "2015 20010-20012 20031"],
    ["Psalmen, Sprüche 1, 2Mo 15", "2015 19001-19150 20001"],
    ["2 Mo 15, 20, 1 Mose 3", "1003 2015 2020"],
    ["Genesis 49; Prov 31;", "1049 20031"],
    ["Jud", "65001"],
  ])("reads %j", (text, value) => {
    expect(parseChapterList(text, books)).toEqual({ value });
  });

  it.each(["Ps 151", "Ps 0", "Ps 5-3", "Foo 1", "Mose 3", "Ps 1 3", "12", "Ps 3-", "P 1"])(
    "names what it cannot read: %j",
    (text) => {
      expect(parseChapterList(`Spr 1; ${text}`, books)).toEqual({ unknown: text });
    },
  );

  it("writes the stored chapters as they can be typed again", () => {
    const value = "2015 19001-19150 20010-20029 20031";
    expect(formatChapterList(value, books, "de")).toBe("2Mo 15; Ps; Spr 10–29, 31");
    expect(formatChapterList(value, books, "en")).toBe("Exo 15; Psa; Pro 10–29, 31");
    expect(parseChapterList(formatChapterList(value, books, "de"), books)).toEqual({ value });
  });

  it("switches one chapter", () => {
    expect(withChapter("19001-19003", 19002, false)).toBe("19001 19003");
    expect(withChapter("19001 19003", 19002, true)).toBe("19001-19003");
    expect(chaptersOf("x 19001-19002 5").size).toBe(2);
  });
});
