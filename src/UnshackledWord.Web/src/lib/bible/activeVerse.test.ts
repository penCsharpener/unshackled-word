import { describe, expect, it, vi } from "vitest";
import { ActiveVerseStore, verseOfHash } from "./activeVerse";

describe("active verse", () => {
  it("reads the verse of a link", () => {
    expect(verseOfHash("#v5")).toBe(5);
    for (const hash of ["", "#v", "#verse5", "#v5a"]) expect(verseOfHash(hash)).toBeUndefined();
  });

  it("starts at verse 1 and tells its listeners about changes only", () => {
    const store = new ActiveVerseStore();
    const listener = vi.fn();
    const unsubscribe = store.subscribe(listener);
    expect(store.verse()).toBe(1);
    store.select(1);
    expect(listener).not.toHaveBeenCalled();
    store.select(3);
    expect(listener).toHaveBeenCalledOnce();
    expect(store.isActive(3)).toBe(true);
    expect(store.isActive(1)).toBe(false);
    unsubscribe();
    store.select(2);
    expect(listener).toHaveBeenCalledOnce();
  });

  it("knows only the verses of the chapter once they are loaded", () => {
    const store = new ActiveVerseStore(99);
    store.setVerses([]);
    expect(store.verse()).toBe(99);
    store.setVerses([1, 2, 3]);
    expect(store.verse()).toBe(1);
    store.select(7);
    expect(store.verse()).toBe(1);
    store.select(2);
    store.setVerses([1, 2]);
    expect(store.verse()).toBe(2);
  });
});
