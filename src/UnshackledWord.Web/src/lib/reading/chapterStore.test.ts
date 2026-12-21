import { describe, expect, it, vi } from "vitest";
import type { MarkResponse } from "./api";
import { ChapterReadingStore, type ReadingChange } from "./chapterStore";

function setup(verses: number[] = [], passId?: number) {
  const calls: {
    change: ReadingChange;
    passId?: number;
    answer: (r: MarkResponse) => void;
    fail: (e: unknown) => void;
  }[] = [];
  const onError = vi.fn();
  const store = new ChapterReadingStore({
    save: (change, pass) =>
      new Promise((resolve, reject) => {
        calls.push({ change, passId: pass, answer: resolve, fail: reject });
      }),
    onError,
  });
  store.load({ passId, verses }, store.editStamp());
  const read = () => Array.from({ length: 12 }, (_, i) => i + 1).filter((v) => store.isRead(v));
  const settle = () => new Promise((resolve) => setTimeout(resolve));
  return { store, calls, onError, read, settle };
}

describe("ChapterReadingStore", () => {
  it("shows a tick at once and saves one after another with the read-through of the first answer", async () => {
    const { store, calls, read, settle } = setup();
    store.mark([1, 2], true);
    store.mark([3], true);
    expect(read()).toEqual([1, 2, 3]);
    await settle();
    expect(calls).toHaveLength(1);
    expect(calls[0]?.passId).toBeUndefined();
    calls[0]?.answer({ passId: 7, changed: [1, 2] });
    await settle();
    expect(calls).toHaveLength(2);
    expect(calls[1]?.passId).toBe(7);
  });

  it("sends only verses that change, and nothing when none does", async () => {
    const { store, calls, settle } = setup([1, 2], 7);
    store.mark([1, 2], true);
    store.mark([2, 3], true);
    await settle();
    expect(calls.map((c) => c.change)).toEqual([{ verses: [3], read: true }]);
  });

  it("undoes only what the server really changed", async () => {
    const { store, calls, read, settle } = setup([], 7);
    store.mark([1, 2, 3], true);
    const change = store.lastChange() as ReadingChange;
    await settle();
    // verse 2 was already ticked on another device
    calls[0]?.answer({ passId: 7, changed: [1, 3] });
    await settle();
    store.undo(change);
    expect(read()).toEqual([2]);
    await settle();
    expect(calls[1]?.change).toEqual({ verses: [1, 3], read: false });
  });

  it("previews a range in both directions without saving", async () => {
    const { store, calls, read, settle } = setup([1, 2, 5], 7);
    store.preview(5, 3, false);
    expect(read()).toEqual([1, 2]);
    store.cancelPreview();
    expect(read()).toEqual([1, 2, 5]);
    await settle();
    expect(calls).toHaveLength(0);
  });

  it("knows the resume point and the unread run up to a verse", () => {
    const { store } = setup([1, 2, 3, 4, 5, 9], 7);
    store.setVerses([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
    expect(store.resumePoint()).toBe(6);
    expect(store.runTo(12)).toEqual([10, 11, 12]);
    expect(store.runTo(7)).toEqual([6, 7]);
    expect(store.runTo(9)).toEqual([]);
    store.mark(store.runTo(12), true);
    expect(store.resumePoint()).toBe(6);
    store.mark([6, 7, 8], true);
    expect(store.resumePoint()).toBeUndefined();
  });

  it("starts the run at the first verse of an unread chapter", () => {
    const { store } = setup();
    store.setVerses([1, 2, 3]);
    expect(store.runTo(2)).toEqual([1, 2]);
  });

  it("ignores a loaded chapter that is older than a tick", () => {
    const { store, read } = setup([1], 7);
    const stamp = store.editStamp();
    store.mark([2], true);
    store.load({ passId: 7, verses: [1] }, stamp);
    expect(read()).toEqual([1, 2]);
  });

  it("reports a failed save and accepts the reloaded chapter afterwards", async () => {
    const { store, calls, onError, read, settle } = setup([1], 7);
    store.mark([2], true);
    await settle();
    calls[0]?.fail(new Error("offline"));
    await settle();
    expect(onError).toHaveBeenCalledOnce();
    store.load({ passId: 7, verses: [1] }, store.editStamp());
    expect(read()).toEqual([1]);
  });
});
