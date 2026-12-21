import type { TFunction } from "i18next";
import { describe, expect, it, vi } from "vitest";
import { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { readingActions } from "./readingActions";

describe("readingActions", () => {
  it("offers the overview right after the chapter", () => {
    const store = new ChapterReadingStore({
      save: async () => ({ changed: [] }),
      onError: () => {},
    });
    store.setVerses([1, 2]);
    const openOverview = vi.fn();
    const actions = readingActions({
      store,
      verses: [1, 2],
      visible: 2,
      goTo: () => {},
      openOverview,
      t: ((key: string) => key) as unknown as TFunction,
    });
    expect(actions.map((a) => a.key)).toEqual(["upTo", "chapter", "overview", "resume", "undo"]);
    const overview = actions[2];
    expect(overview?.disabled).toBeFalsy();
    overview?.onSelect();
    expect(openOverview).toHaveBeenCalledOnce();
  });
});
