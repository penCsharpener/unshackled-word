import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useCallback, useState } from "react";
import { MemoryRouter } from "react-router";
import { beforeEach, expect, it, vi } from "vitest";
import "@/i18n";
import { bibleApi } from "@/lib/bible/api";
import { toggleKeys } from "@/lib/colorLayers/chapterKeys";
import { ColorRuleChapterBox } from "./ColorRuleChapterBox";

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
vi.mock("@/lib/auth/AuthContext", () => ({
  useAuth: () => ({ status: "anonymous", user: null, hasRole: () => false }),
}));

const german = (
  [["Denn", "G1063"], ["so"], ["Gott", "G2316"], ["Welt", "G2889"], ["Gottes", "G2316"]] as const
).map(([wordInContext, strongs], i) => ({
  id: i + 1,
  verse: 1,
  positionInVerse: i + 1,
  wordInContext,
  strongs,
}));

const keysNow = vi.fn();
function Editor() {
  const [keys, setKeys] = useState<string[]>([]);
  keysNow(keys);
  const toggle = useCallback(
    (word: readonly string[]) => setKeys((current) => toggleKeys(current, word)),
    [],
  );
  return <ColorRuleChapterBox keys={keys} onToggle={toggle} />;
}

beforeEach(() => {
  vi.restoreAllMocks();
  renders.clear();
  vi.spyOn(bibleApi, "structure").mockResolvedValue({
    books: [
      {
        id: 43,
        testament: "nt",
        nameDe: "Johannes",
        nameEn: "John",
        abbreviationDe: "Joh",
        abbreviationEn: "John",
        versesPerChapter: [1, 1, 1],
      },
    ],
  });
  vi.spyOn(bibleApi, "chapterWords").mockResolvedValue({
    bibleBookId: 43,
    chapter: 3,
    words: german,
  });
  vi.spyOn(bibleApi, "chapterOriginals").mockResolvedValue({
    bibleBookId: 43,
    chapter: 3,
    language: "greek",
    verses: [
      { verse: 1, links: [], words: [{ id: 9, position: 1, original: "θεὸς", strongs: "G2316" }] },
    ],
  });
});

async function openChapter() {
  const user = userEvent.setup();
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter>
        <Editor />
      </MemoryRouter>
    </QueryClientProvider>,
  );
  expect(bibleApi.chapterWords).not.toHaveBeenCalled();
  await user.click(screen.getByRole("button", { name: "Wörter aus einem Kapitel wählen" }));
  await user.click(await screen.findByRole("button", { name: "Buch wählen" }));
  await user.click(screen.getByRole("button", { name: "Johannes" }));
  await user.click(screen.getByRole("button", { name: "Johannes 3" }));
  return { user, text: within(await screen.findByRole("region", { name: "Johannes 3" })) };
}

it("adds the number of a clicked word, marks all its words, and takes it out again", async () => {
  const { user, text } = await openChapter();
  expect(text.queryByRole("button", { name: "so" })).not.toBeInTheDocument();
  await user.click(text.getByRole("button", { name: "Gott" }));
  expect(keysNow).toHaveBeenLastCalledWith(["G2316"]);
  expect(text.getByRole("button", { name: "Gottes" })).toHaveAttribute("aria-pressed", "true");
  expect(text.getByRole("button", { name: "Welt" })).toHaveAttribute("aria-pressed", "false");
  await user.click(text.getByRole("button", { name: "Gottes" }));
  expect(keysNow).toHaveBeenLastCalledWith([]);
});

it("keeps the choice when the text changes to the original", async () => {
  const { user, text } = await openChapter();
  await user.click(text.getByRole("button", { name: "Gott" }));
  expect(screen.queryByRole("button", { name: "Septuaginta" })).not.toBeInTheDocument();
  await user.click(screen.getByRole("button", { name: "Grundtext" }));
  expect(await screen.findByRole("button", { name: "θεὸς" })).toHaveAttribute(
    "aria-pressed",
    "true",
  );
});

it("re-renders only the words whose mark changes", async () => {
  const { user, text } = await openChapter();
  renders.clear();
  await user.click(text.getByRole("button", { name: "Gott" }));
  expect(Object.fromEntries(renders)).toEqual({ Gott: 1, Gottes: 1 });
  renders.clear();
  await user.click(text.getByRole("button", { name: "Welt" }));
  expect(Object.fromEntries(renders)).toEqual({ Welt: 1 });
});
