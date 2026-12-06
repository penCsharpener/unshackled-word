import { describe, expect, it } from "vitest";
import { proposedEpignosis } from "@/test/fixtures/composition";
import {
  type CompositionDraft,
  type DraftPart,
  draftFromSet,
  isHebrewRootLetters,
  normalizeStrongsKey,
  toSaveBody,
  validateDraft,
} from "./review";

const part = (changes: Partial<DraftPart>, id = 1): DraftPart => ({
  id,
  kind: "stem",
  mode: "key",
  key: { strongs: "G1108" },
  form: "",
  hedged: false,
  ...changes,
});

describe("composition review helpers", () => {
  it("starts the draft from a set in position order, else with one empty part", () => {
    const draft = draftFromSet(proposedEpignosis, "greek");
    expect(draft.outcome).toBe("links");
    expect(draft.parts.map((p) => p.key?.strongs)).toEqual(["G1909", "G1108"]);
    const empty = draftFromSet(undefined, "hebrew");
    expect(empty.parts).toHaveLength(1);
    expect(empty.parts[0]?.kind).toBe("root");
  });

  it("checks the rules the editor can see before saving", () => {
    const draft = (parts: DraftPart[]): CompositionDraft => ({ outcome: "links", parts });
    expect(validateDraft(draft([]), "G1922", "greek")).toEqual([{ code: "noParts" }]);
    expect(validateDraft(draft([part({ key: null })]), "G1922", "greek")).toEqual([
      { code: "keyMissing", part: 1 },
    ]);
    expect(validateDraft(draft([part({ key: { strongs: "G1922" } })]), "G1922", "greek")).toEqual([
      { code: "selfPart", part: 1 },
    ]);
    expect(
      validateDraft(
        draft([part({}, 1), part({ kind: "prefix", key: { strongs: "G1909" } }, 2)]),
        "G1922",
        "greek",
      ),
    ).toEqual([{ code: "stemLast" }]);
    expect(validateDraft(draft([part({}, 1), part({}, 2)]), "G1922", "greek")).toEqual([
      { code: "stemCount" },
    ]);
    expect(
      validateDraft(draft([part({ kind: "derivedFrom", mode: "form", form: "x" })]), "G1", "greek"),
    ).toEqual([{ code: "formNotAllowed", part: 1 }]);
    expect(
      validateDraft(draft([part({ kind: "root", mode: "form", form: "abc" })]), "H1", "hebrew"),
    ).toEqual([{ code: "rootLetters", part: 1 }]);
    expect(validateDraft({ outcome: "primitive", parts: [] }, "G1", "greek")).toEqual([]);
  });

  it("accepts 2 to 4 Hebrew consonants with points", () => {
    expect(isHebrewRootLetters("בנה")).toBe(true);
    expect(isHebrewRootLetters("בָּנָה")).toBe(true);
    expect(isHebrewRootLetters("ב")).toBe(false);
    expect(isHebrewRootLetters("בנהלמ")).toBe(false);
  });

  it("builds the PUT body: keys or forms for links, no parts otherwise", () => {
    expect(
      toSaveBody({
        outcome: "links",
        parts: [
          part({ kind: "prefix", mode: "form", form: " ἀ- ", key: null }, 1),
          part({ hedged: true }, 2),
        ],
      }),
    ).toEqual({
      outcome: "links",
      parts: [
        { kind: "prefix", form: "ἀ-", hedged: false },
        { kind: "stem", key: "G1108", hedged: true },
      ],
    });
    expect(toSaveBody({ outcome: "foreign", parts: [part({})] })).toEqual({
      outcome: "foreign",
      parts: [],
    });
  });

  it("normalizes typed Strong's keys as the lexicon writes them", () => {
    expect(normalizeStrongsKey("g94")).toBe("G0094");
    expect(normalizeStrongsKey("h1254A")).toBe("H1254A");
    expect(normalizeStrongsKey("G21502")).toBe("G21502");
    expect(normalizeStrongsKey("ἐπί")).toBeNull();
    expect(normalizeStrongsKey("G0")).toBeNull();
  });
});
