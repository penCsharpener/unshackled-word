import { act, render } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { expect, it, vi } from "vitest";
import { OriginalTagStore, OriginalTagsContext } from "@/lib/colorLayers/originalTags";
import type { ColorStyle } from "@/lib/colorLayers/types";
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
  // the Grundtext of the chapter, asked for by Septuagint words only
  useQuery: (options: { enabled?: boolean }) => ({
    data: options.enabled
      ? { verses: [{ verse: 1, links: [], words: [{ id: 61, position: 1, original: "א" }] }] }
      : undefined,
  }),
}));

const originalWords = ["בְּרֵאשִׁית", "בָּרָא", "אֱלֹהִים"].map((original, i) => ({
  id: 61 + i,
  position: i + 1,
  original,
}));
const styles = [
  { id: 1, name: "a", bold: true, italic: false, quotesDouble: false },
] as ColorStyle[];

it("shows a tag on its Hebrew words and renders only the bold ones for it (render count)", () => {
  const store = new OriginalTagStore();
  const { getByText, container } = render(
    <MemoryRouter>
      <OriginalTagsContext value={store}>
        <OriginalVerse
          variant="margin"
          data={{ language: "hebrew", originalWords }}
          reference="1. Mose 1,1"
          tagAt={{ bookId: 1, chapter: 1, verse: 1 }}
        />
      </OriginalTagsContext>
    </MemoryRouter>,
  );
  expect(container.querySelectorAll("[data-tag-word]")).toHaveLength(3);
  renders.clear();
  act(() =>
    store.set([
      {
        chapter: 1,
        styles,
        tags: [{ id: "s1", styleId: 1, german: [], original: [{ verse: 1, from: 2, to: 2 }] }],
      },
    ]),
  );
  expect(getByText("בָּרָא")).toHaveClass("tag-bold");
  expect(getByText("אֱלֹהִים")).not.toHaveClass("tag-bold");
  expect(Object.fromEntries(renders)).toEqual({ בָּרָא: 1 });
});

it("shows the tags of the linked Hebrew words on Septuagint words", () => {
  const store = new OriginalTagStore();
  store.set([
    {
      chapter: 1,
      styles,
      tags: [{ id: "s1", styleId: 1, german: [], original: [{ verse: 1, from: 1, to: 1 }] }],
    },
  ]);
  const lxxWords = ["ἐν", "ἀρχῇ"].map((original, i) => ({
    id: 71 + i,
    position: i + 1,
    original,
    lxx: { ref: "Gen 1,1", hebrewWordIds: [], tagHebrewWordIds: i === 1 ? [61] : [] },
  }));
  const { getByText } = render(
    <MemoryRouter>
      <OriginalTagsContext value={store}>
        <OriginalVerse
          variant="margin"
          data={{ language: "lxx", originalWords: lxxWords }}
          reference="1. Mose 1,1"
          tagAt={{ bookId: 1, chapter: 1, verse: 1 }}
        />
      </OriginalTagsContext>
    </MemoryRouter>,
  );
  expect(getByText("ἀρχῇ")).toHaveClass("tag-bold");
  expect(getByText("ἐν")).not.toHaveClass("tag-bold");
});
