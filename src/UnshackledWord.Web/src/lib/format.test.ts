import { describe, expect, it } from "vitest";
import { formatPercent } from "./format";

const plain = (text: string) => text.replace(/\s/g, " ");

describe("formatPercent", () => {
  it.each([
    [24, "de", "24 %"],
    [61.3, "de", "61,3 %"],
    [61.3, "en", "61.3%"],
    [0.17, "de", "0,1 %"],
    [99.99, "en", "99.9%"],
    [100, "en", "100%"],
  ])("writes %d in %s as %s", (value, language, expected) => {
    expect(plain(formatPercent(value, language))).toBe(expected);
  });

  it("does not lose a tenth to binary fractions", () => {
    for (let tenth = 0; tenth <= 1000; tenth++) {
      expect(formatPercent(tenth / 10, "en")).toBe(`${tenth / 10}%`);
    }
  });
});
