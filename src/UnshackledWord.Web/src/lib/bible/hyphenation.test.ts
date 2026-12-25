import { describe, expect, it } from "vitest";
import patterns from "@/assets/hyphenation/hyph-de-1996.tex?raw";
import { createHyphenator } from "./hyphenation";

const breaks = createHyphenator(patterns);
const split = (word: string) => {
  let from = 0;
  const parts = breaks(word).map((at) => {
    const part = word.slice(from, at);
    from = at;
    return part;
  });
  return [...parts, word.slice(from)].join("|");
};

describe("createHyphenator", () => {
  it.each([
    ["Ausdehnung", "Aus|deh|nung"],
    ["hinaus", "hin|aus"],
    ["Schneidewerkzeug", "Schnei|de|werk|zeug"],
    ["Totenauferstehung)", "To|ten|auf|er|ste|hung)"],
    ["Beth-El", "Beth-|El"],
    ["Licht!", "Licht!"],
    ["Ada", "Ada"],
    ["Erde", "Erde"],
  ])("breaks %s", (word, expected) => {
    expect(split(word)).toBe(expected);
  });

  it("refuses a file without patterns", () => {
    expect(() => createHyphenator("<!doctype html>")).toThrow();
  });
});
