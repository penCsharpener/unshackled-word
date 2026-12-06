import { describe, expect, it } from "vitest";
import { foldWord, wordMatcher } from "./wordFilter";

describe("foldWord", () => {
  it("drops Greek accents and breathings and folds the final sigma", () => {
    expect(foldWord("ἀδικία")).toBe("αδικια");
    expect(foldWord("Ἰησοῦς")).toBe("ιησουσ");
    expect(foldWord("ἀ-")).toBe("α");
  });

  it("drops Hebrew points and accents and folds the final letters", () => {
    expect(foldWord("בָּרָא")).toBe("ברא");
    expect(foldWord("אֱלֹהִ֑ים")).toBe("אלהימ");
    expect(foldWord("שָׁלוֹם")).toBe("שלומ");
    expect(foldWord("כָּל־")).toBe("כל");
  });
});

describe("wordMatcher", () => {
  const greek = { key: "G0094", lemma: "ἄδικος", transliteration: "adikos", gloss: "unjust" };
  const hebrew = { key: "H1254A", lemma: "בָּרָא", transliteration: "bara", gloss: "to create" };
  const peace = { key: "H7965", lemma: "שָׁלוֹם", gloss: "peace" };

  it("is null for an empty filter", () => {
    expect(wordMatcher("  ")).toBeNull();
  });

  it("finds a Greek word typed without accents", () => {
    const match = wordMatcher("αδικοσ");
    expect(match?.(greek)).toBe(true);
    expect(match?.(hebrew)).toBe(false);
    expect(wordMatcher("ἀδικ")?.(greek)).toBe(true);
  });

  it("finds a Hebrew word typed without points, also with a final letter", () => {
    expect(wordMatcher("ברא")?.(hebrew)).toBe(true);
    expect(wordMatcher("שלום")?.(peace)).toBe(true);
    expect(wordMatcher("שלומ")?.(peace)).toBe(true);
    expect(wordMatcher("ברא")?.(greek)).toBe(false);
  });

  it("finds a Strong's key typed short or padded, and its letter variants", () => {
    expect(wordMatcher("g94")?.(greek)).toBe(true);
    expect(wordMatcher("G0094")?.(greek)).toBe(true);
    expect(wordMatcher("H1254")?.(hebrew)).toBe(true);
    expect(wordMatcher("G0619")?.(greek)).toBe(false);
  });

  it("finds the transliteration and the English gloss", () => {
    expect(wordMatcher("Bara")?.(hebrew)).toBe(true);
    expect(wordMatcher("create")?.(hebrew)).toBe(true);
    expect(wordMatcher("create")?.(greek)).toBe(false);
  });
});
