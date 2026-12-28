import { act, render } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { beforeEach, expect, it, vi } from "vitest";
import { lxxOriginalWords } from "@/lib/bible/lxx";
import type { LxxUnit } from "@/lib/bible/types";
import { WordSelectionStore } from "@/lib/bible/wordSelection";
import { OriginalVerse } from "./OriginalVerse";

/** Renders per word: each word asks once per render for the separator after it. */
const renders = vi.hoisted(() => new Map<string, number>());
vi.mock("@/lib/bible/words", async (original) => {
  const words = await original<typeof import("@/lib/bible/words")>();
  return {
    ...words,
    separatorAfter: (text: string) => {
      renders.set(text, (renders.get(text) ?? 0) + 1);
      return words.separatorAfter(text);
    },
  };
});
vi.mock("@/lib/bible/queries", () => ({ useGreekEditions: () => ({ data: undefined }) }));
vi.mock("@tanstack/react-query", async (original) => ({
  ...(await original<typeof import("@tanstack/react-query")>()),
  useQuery: () => ({ data: undefined }),
}));

const originalWords = lxxOriginalWords([
  {
    bibleBookId: 1,
    chapter: 1,
    verse: 1,
    subverse: 0,
    words: ["ΕΝ", "ΑΡΧΗ", "ἐποίησεν", "θεὸς"].map((greek, i) => ({
      id: 51 + i,
      position: i + 1,
      greek,
    })),
  } as LxxUnit,
]);

beforeEach(() => renders.clear());

it("re-renders only the Septuagint words whose mark changes", () => {
  const store = new WordSelectionStore();
  store.setLxxLinks(
    new Map([
      [900, [51, 52]],
      [901, [53]],
    ]),
  );
  const { getByText } = render(
    <MemoryRouter>
      <OriginalVerse
        variant="margin"
        data={{ language: "lxx", originalWords }}
        reference="1. Mose 1,1"
        selection={store}
      />
    </MemoryRouter>,
  );
  const since = () => {
    const counts = Object.fromEntries(renders);
    renders.clear();
    return counts;
  };
  expect(since()).toEqual({ ΕΝ: 1, ΑΡΧΗ: 1, ἐποίησεν: 1, θεὸς: 1 });
  act(() => store.hoverOriginals([900]));
  expect(getByText("ΑΡΧΗ")).toHaveClass("bg-mark-linked");
  expect(since()).toEqual({ ΕΝ: 1, ΑΡΧΗ: 1 });
  act(() => store.hoverOriginals([901]));
  expect(since()).toEqual({ ΕΝ: 1, ΑΡΧΗ: 1, ἐποίησεν: 1 });
  act(() => store.hoverOriginals([901]));
  expect(since()).toEqual({});
});
