import { describe, expect, it } from "vitest";
import { isGrammarQuery } from "./grammarSearch";
import { parsePageQuery } from "./pageQuery";
import { markedSearch } from "./searchState";

describe("parsePageQuery", () => {
  it.each([
    ["p1100", 1100],
    ["P1100", 1100],
    ["S. 1100", 1100],
    ["s.1100", 1100],
    ["S 1100", 1100],
    ["s 1100", 1100],
    ["  S.  40 ", 40],
    ["p. 40", 40],
    ["p 40", 40],
    ["page 1100", 1100],
    ["Seite 1100", 1100],
    ["p0", 0],
  ])("reads %j as page %i", (query, page) => {
    expect(parsePageQuery(query)).toBe(page);
  });

  it.each([
    "",
    "1100",
    "S",
    "Seite",
    "p",
    "Ps 1100",
    "Ps 119",
    "Spr 1",
    "Sach 11",
    "Phil 3,2",
    "1. Petr 2",
    "G26",
    "H430",
    "S. 1100 Gnade",
    "Gnade p40",
    "Seite an Seite",
    "pp 4",
    "p100000",
    "p4-6",
    "-p4",
    '"Seite 3"',
    "agape Kasus:nom",
  ])("leaves %j alone", (query) => {
    expect(parsePageQuery(query)).toBeUndefined();
  });

  it("marks no words for a page query, also below the two columns", () => {
    const search = { query: "S. 1100", tab: "originals" as const, mark: true };
    expect(markedSearch(search, isGrammarQuery, true)).toBeNull();
    expect(markedSearch(search, isGrammarQuery, false)).toBeNull();
    expect(markedSearch({ ...search, query: "Gnade" }, isGrammarQuery, true)).not.toBeNull();
  });
});
