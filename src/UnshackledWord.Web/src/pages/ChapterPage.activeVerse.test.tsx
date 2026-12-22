import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { READER_LEFT_KEY, READER_RIGHT_KEY } from "@/lib/bible/readerSettings";
import type { BibleStructureBook, GetChapterOriginalsResponse } from "@/lib/bible/types";
import { fixtureBooks, fixtureChapterWords } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";
import type * as VerseReferencesModule from "./chapter/VerseReferences";
import type * as VerseRowModule from "./chapter/VerseRow";
import type * as VerseSideModule from "./chapter/VerseSide";

/** Renders of the verse rows (`v1`), of what stands in them (`side1`) and of the list in the pane. */
const renders = vi.hoisted(() => new Map<string, number>());
const count = vi.hoisted(() => (key: string) => renders.set(key, (renders.get(key) ?? 0) + 1));
vi.mock("./chapter/VerseRow", async (original) => {
  const actual = await original<typeof VerseRowModule>();
  return {
    VerseRow: (props: VerseRowModule.VerseRowProps) => {
      count(`v${props.verse}`);
      return actual.VerseRow(props);
    },
  };
});
vi.mock("./chapter/VerseSide", async (original) => {
  const { VerseSide } = await original<typeof VerseSideModule>();
  return {
    VerseSide: (props: VerseSideModule.VerseSideProps) => {
      count(`side${props.verse}`);
      return <VerseSide {...props} />;
    },
  };
});
vi.mock("./chapter/VerseReferences", async (original) => {
  const actual = await original<typeof VerseReferencesModule>();
  return {
    ...actual,
    VerseReferences: (props: VerseReferencesModule.VerseReferencesProps) => {
      count("pane");
      return <actual.VerseReferences {...props} />;
    },
  };
});

const john: BibleStructureBook = {
  id: 43,
  testament: "nt",
  nameDe: "Johannes",
  nameEn: "John",
  abbreviationDe: "Joh",
  abbreviationEn: "John",
  versesPerChapter: Array<number>(21).fill(20),
};
/** The fixture chapter with a third verse, so that a row stays out of a change. Invented words. */
const words = {
  ...fixtureChapterWords,
  words: [
    ...fixtureChapterWords.words,
    { id: 31, verse: 3, positionInVerse: 1, wordInContext: "Drittens" },
  ],
};
const originals: GetChapterOriginalsResponse = {
  bibleBookId: 43,
  chapter: 3,
  language: "greek",
  verses: [{ verse: 1, words: [{ id: 901, position: 1, original: "ΑΛΦΑ" }], links: [] }],
};
const psalm = { bibleBookId: 19, chapter: 33, verse: 6 };
const genesis = { bibleBookId: 1, chapter: 1, verse: 3, endVerse: 4 };

let requests: string[];
/** Answers held back until the test releases them. */
let held: Map<string, () => void>;

function stubServer(hold: string[] = []) {
  requests = [];
  held = new Map();
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      requests.push(url);
      const part = hold.find((h) => url.includes(h));
      if (part) await new Promise<void>((resolve) => held.set(part, resolve));
      const json = (body: unknown) => new Response(JSON.stringify(body));
      if (url.includes("/meta-bible/structure")) return json({ books: [...fixtureBooks, john] });
      if (url.includes("/auth/me")) return new Response("", { status: 401 });
      if (url.includes("chapterOriginals")) return json(originals);
      if (url.includes("chapterWords")) return json(words);
      if (url.includes("chapterCrossReferences")) {
        return json({
          bibleBookId: 43,
          chapter: 3,
          verses: [
            { verse: 1, references: [psalm] },
            { verse: 2, references: [psalm, genesis] },
          ],
        });
      }
      if (url.includes("crossReferenceTexts")) {
        return json({
          references: [
            { ...psalm, verses: [{ verse: 6, text: "Erfundener Psalmvers" }] },
            {
              ...genesis,
              verses: [
                { verse: 3, text: "Erster Satz" },
                { verse: 4, text: "Zweiter Satz" },
              ],
            },
          ],
        });
      }
      return new Response("{}", { status: 404 });
    }),
  );
}

async function openChapter(rem: number, path = "/bible/43/3") {
  vi.stubGlobal("matchMedia", (query: string) => ({
    matches: rem >= Number(/([\d.]+)rem/.exec(query)?.[1] ?? Number.POSITIVE_INFINITY),
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: [path] },
  );
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  await screen.findByText("Dieser");
  return router;
}

const pane = (verse: number) =>
  screen.findByRole("group", { name: `Querverweise zu Vers ${verse}` });
const choose = (verse: number) =>
  userEvent.click(screen.getByRole("button", { name: `Vers ${verse} wählen` }));
const activeRows = () => [...document.querySelectorAll("[data-active]")].map((row) => row.id);
const texts = () => requests.filter((url) => url.includes("crossReferenceTexts"));

beforeEach(async () => {
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  await i18n.changeLanguage("de");
  stubServer();
});
afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
});

describe("ChapterPage study data of the active verse", () => {
  it("shows the references of every verse in its row on the right, the text only on hover", async () => {
    await openChapter(130);
    expect(document.querySelector("[data-columns]")).toHaveAttribute("data-columns", "both");
    const first = await pane(1);
    const second = await pane(2);
    expect(first.closest(".verse-row")).toHaveAttribute("id", "v1");
    expect(second.closest(".verse-row")).toHaveAttribute("id", "v2");
    expect(second).toHaveAttribute("data-side", "right");
    expect(within(first).getAllByRole("link")).toHaveLength(1);
    expect(within(second).getAllByRole("link")).toHaveLength(2);
    // verse 3 has none
    expect(screen.queryByRole("group", { name: "Querverweise zu Vers 3" })).toBeNull();
    expect(document.querySelector(".reader-pane")).toBeNull();
    expect(texts()).toHaveLength(0);
    // the original text stays on the left meanwhile
    expect(document.querySelector('[data-original-word-id="901"]')).not.toBeNull();

    await userEvent.hover(within(first).getByRole("link"));
    expect(await screen.findByText("Erfundener Psalmvers")).toBeInTheDocument();
    expect(texts()).toHaveLength(1);
  });

  it("numbers the verses of the original text in the column", async () => {
    await openChapter(90);
    const original = await screen.findByRole("group", { name: "Grundtext von Vers 1" });
    expect(original.querySelector("[data-verse-number]")).toHaveTextContent("1");
  });

  it("re-renders only the two affected verse rows (render count)", async () => {
    await openChapter(130);
    await pane(2);
    await screen.findByText("ΑΛΦΑ");
    const before = new Map(renders);
    await choose(2);
    await waitFor(() => expect(activeRows()).toEqual(["v2"]));
    const changed = [...renders.keys()].filter((key) => renders.get(key) !== before.get(key));
    expect(changed.sort()).toEqual(["v1", "v2"]);
    expect(renders.get("v1")).toBe((before.get("v1") ?? 0) + 1);
    expect(renders.get("v2")).toBe((before.get("v2") ?? 0) + 1);
  });

  it("follows an opened word and keeps the verse when the word closes", async () => {
    await openChapter(130);
    await waitFor(() => expect(activeRows()).toEqual(["v1"]));
    await userEvent.click(screen.getByRole("button", { name: "Grundtext zu „Dieser“ anzeigen" }));
    const detail = await screen.findByRole("dialog", { name: "Grundtext zu „Dieser“" });
    expect(detail.closest("[data-flyout]")).toHaveAttribute("data-flyout", "over-right");
    await waitFor(() => expect(activeRows()).toEqual(["v2"]));
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    await waitFor(() => expect(activeRows()).toEqual(["v2"]));
  });

  it("keeps a chosen verse while an open word is hovered over: choosing closes the word", async () => {
    await openChapter(130);
    await userEvent.click(screen.getByRole("button", { name: "Grundtext zu „Dieser“ anzeigen" }));
    await screen.findByRole("dialog");
    await choose(1);
    expect(screen.queryByRole("dialog")).toBeNull();
    await userEvent.hover(screen.getByRole("button", { name: "Grundtext zu „Dieser“ anzeigen" }));
    expect(activeRows()).toEqual(["v1"]);
  });

  it("takes the verse of a link, ignores one the chapter does not have and starts anew in another chapter", async () => {
    const router = await openChapter(130, "/bible/43/3#v2");
    await waitFor(() => expect(activeRows()).toEqual(["v2"]));
    await act(() => router.navigate("/bible/43/3#v3"));
    await waitFor(() => expect(activeRows()).toEqual(["v3"]));
    await choose(1);
    await act(() => router.navigate("/bible/43/3#v3"));
    await waitFor(() => expect(activeRows()).toEqual(["v3"]));
    await act(() => router.navigate("/bible/43/3#v99"));
    await waitFor(() => expect(activeRows()).toEqual(["v3"]));
    await act(() => router.navigate("/bible/43/4"));
    await waitFor(() => expect(activeRows()).toEqual(["v1"]));
  });

  it("switches the right column to similar verses, remembers it, and hides it", async () => {
    await openChapter(130);
    await pane(1);
    await userEvent.click(screen.getByRole("tab", { name: "Ähnlich" }));
    expect(localStorage.getItem(READER_RIGHT_KEY)).toBe("similar");
    expect(localStorage.getItem(READER_LEFT_KEY)).toBeNull();
    expect(screen.getByRole("tab", { name: "Grundtext" })).toHaveAttribute("aria-selected", "true");
    const toggle = screen.getByRole("button", { name: "Rechte Spalte ein- oder ausblenden" });
    await userEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-pressed", "false");
    expect(document.querySelector("[data-columns]")).toHaveAttribute("data-columns", "left");
    expect(document.querySelector(".reader-pane")).toBeNull();
  });

  it("with one side column shows the references of every verse there", async () => {
    localStorage.setItem(READER_LEFT_KEY, "tsk");
    await openChapter(90);
    expect((await pane(1)).closest(".verse-row")).toHaveAttribute("id", "v1");
    expect((await pane(2)).closest(".verse-row")).toHaveAttribute("id", "v2");
    expect(document.querySelector(".reader-pane")).toBeNull();
    expect(screen.queryByRole("button", { name: /Rechte Spalte/ })).toBeNull();
  });

  it("without side columns shows the references as links under every verse", async () => {
    await openChapter(70);
    await userEvent.click(screen.getByRole("button", { name: "Kapitelmenü" }));
    await userEvent.click(screen.getByRole("menuitemcheckbox", { name: "Verweise" }));
    const first = await pane(1);
    expect(first.closest(".verse-row")).toHaveAttribute("id", "v1");
    expect((await pane(2)).closest(".verse-row")).toHaveAttribute("id", "v2");
    expect(within(first).getAllByRole("link")).toHaveLength(1);
    expect(document.querySelector(".reader-pane")).toBeNull();
    expect(texts()).toHaveLength(0);
  });

  it("says that a verse has no original text only once the text has loaded", async () => {
    stubServer(["chapterOriginals"]);
    await openChapter(130);
    await waitFor(() => expect(held.size).toBe(1));
    expect(screen.queryByText("Kein Grundtext für diesen Vers")).toBeNull();
    held.get("chapterOriginals")?.();
    // verses 2 and 3 have none in the fixture
    expect(await screen.findAllByText("Kein Grundtext für diesen Vers")).toHaveLength(2);
  });
});
