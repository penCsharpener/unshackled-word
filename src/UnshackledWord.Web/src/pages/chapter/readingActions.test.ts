import type { TFunction } from "i18next";
import { describe, expect, it, vi } from "vitest";
import { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { readingActions } from "./readingActions";

describe("readingActions", () => {
  it("offers the verse ring and the overview right after the chapter", () => {
    const store = new ChapterReadingStore({
      save: async () => ({ changed: [] }),
      onError: () => {},
    });
    store.setVerses([1, 2]);
    const openOverview = vi.fn();
    const openVerseRing = vi.fn();
    const actions = readingActions({
      store,
      verses: [1, 2],
      visible: 2,
      goTo: () => {},
      openVerseRing,
      openOverview,
      t: ((key: string) => key) as unknown as TFunction,
    });
    expect(actions.map((a) => a.key)).toEqual([
      "upTo",
      "chapter",
      "verses",
      "overview",
      "resume",
      "undo",
    ]);
    actions[2]?.onSelect();
    expect(openVerseRing).toHaveBeenCalledOnce();
    expect(openOverview).not.toHaveBeenCalled();
    const overview = actions[3];
    expect(overview?.disabled).toBeFalsy();
    overview?.onSelect();
    expect(openOverview).toHaveBeenCalledOnce();
  });
});
