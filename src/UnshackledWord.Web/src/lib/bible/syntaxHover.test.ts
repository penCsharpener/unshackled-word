import { describe, expect, it, vi } from "vitest";
import { buildSyntaxIndex, createSyntaxHoverStore, SYNTAX_FLASH_MS } from "./syntaxHover";
import type { GetChapterOriginalsResponse, GetSyntaxChapterResponse } from "./types";

const target = (stepWordId: number, verse: number) => ({
  stepWordId,
  bibleBookId: 66,
  chapter: 1,
  verse,
  form: "x",
});

const syntax: GetSyntaxChapterResponse = {
  bibleBookId: 66,
  chapter: 1,
  language: "greek",
  verses: [
    {
      hebRefId: 1,
      verse: 1,
      words: [
        { stepWordId: 11, relation: "det", head: target(12, 1) },
        { stepWordId: 12, relation: "s", head: target(13, 1) },
        { stepWordId: 13, relation: "v" },
      ],
    },
    { hebRefId: 2, verse: 2, words: [{ stepWordId: 21, relation: "v" }] },
    {
      hebRefId: 3,
      verse: 3,
      words: [
        { stepWordId: 31, relation: "gen", head: target(32, 3), referents: [target(12, 1)] },
        { stepWordId: 32, relation: "v", subjectRefs: [target(13, 1)] },
      ],
    },
  ],
};

const originals: GetChapterOriginalsResponse = {
  bibleBookId: 66,
  chapter: 1,
  language: "greek",
  verses: [
    {
      verse: 1,
      words: [
        { id: 11, position: 1, original: "ὁ" },
        { id: 12, position: 2, original: "θεὸς" },
      ],
      links: [
        { germanId: 101, originalId: 12 },
        { germanId: 102, originalId: 12 },
      ],
    },
  ],
};

const index = buildSyntaxIndex(syntax, originals);

describe("buildSyntaxIndex", () => {
  it("maps STEP words to their verse, form and Elberfelder words", () => {
    expect(index.verseOf.get(31)).toBe(3);
    expect(index.formOf.get(12)).toBe("θεὸς");
    expect(index.elbIdsOf.get(12)).toEqual([101, 102]);
  });

  it("knows dependents and reverse referents", () => {
    expect(index.dependentsOf.get(12)).toEqual([11]);
    expect(index.referredByOf.get(12)).toEqual([31]);
    expect(index.referredByOf.get(13)).toEqual([32]);
  });

  it("gives every role of a hovered word", () => {
    expect([...index.rolesOf(12)]).toEqual([
      [12, "self"],
      [13, "head"],
      [31, "ref"],
      [11, "dep"],
    ]);
    // the forward referent and the head of the other word
    expect(new Map(index.rolesOf(31))).toEqual(
      new Map([
        [31, "self"],
        [32, "head"],
        [12, "ref"],
      ]),
    );
  });

  it("gives nothing for a word without syntax data", () => {
    expect(index.rolesOf(999).size).toBe(0);
  });
});

describe("createSyntaxHoverStore", () => {
  it("marks the roles per verse and clears them", () => {
    const store = createSyntaxHoverStore(index);
    store.hover(11);
    expect(store.marksFor(1).get(11)).toBe("self");
    expect(store.marksFor(1).get(12)).toBe("head");
    store.hover(undefined);
    expect(store.marksFor(1).size).toBe(0);
  });

  it("keeps the same marks instance for a verse a hover does not touch", () => {
    const store = createSyntaxHoverStore(index);
    const before = store.marksFor(2);
    store.hover(11);
    expect(store.marksFor(2)).toBe(before);
    store.hover(12);
    expect(store.marksFor(2)).toBe(before);
    // verse 1 keeps its instance when its own marks stay the same
    store.hover(11);
    const first = store.marksFor(1);
    store.hover(11);
    expect(store.marksFor(1)).toBe(first);
  });

  it("reaches other verses (αὐτοῦ in verse 3 marks the word in verse 1)", () => {
    const store = createSyntaxHoverStore(index);
    store.hover(31);
    expect(store.marksFor(3).get(31)).toBe("self");
    expect(store.marksFor(1).get(12)).toBe("ref");
    expect(store.marksFor(2).size).toBe(0);
  });

  it("notifies subscribers until they unsubscribe", () => {
    const store = createSyntaxHoverStore(index);
    const listener = vi.fn();
    const unsubscribe = store.subscribe(listener);
    store.hover(11);
    store.hover(11);
    expect(listener).toHaveBeenCalledTimes(1);
    unsubscribe();
    store.hover(12);
    expect(listener).toHaveBeenCalledTimes(1);
  });

  it("flashes a word for a while", () => {
    vi.useFakeTimers();
    try {
      const store = createSyntaxHoverStore(index);
      store.flash(12);
      expect(store.marksFor(1).get(12)).toBe("flash");
      vi.advanceTimersByTime(SYNTAX_FLASH_MS);
      expect(store.marksFor(1).size).toBe(0);
    } finally {
      vi.useRealTimers();
    }
  });

  it("drops hover and flash when another chapter's index arrives", () => {
    const store = createSyntaxHoverStore(index);
    store.hover(11);
    store.setIndex(buildSyntaxIndex(undefined, undefined));
    expect(store.hovered()).toBeUndefined();
    expect(store.marksFor(1).size).toBe(0);
  });
});
