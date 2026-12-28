import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { memo } from "react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type * as BookPageModule from "@/components/BookPage";
import type * as ButtonModule from "@/components/Button";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { setReaderView } from "@/lib/bible/readerView";
import type {
  BibleStructureBook,
  GetBookTextResponse,
  GetWordsOfChapterResponse,
} from "@/lib/bible/types";
import { setActiveColorLayer } from "@/lib/colorLayers/choice";
import { ChapterPage } from "./ChapterPage";

vi.mock("@/lib/bible/bookMeasure", async () => ({
  measureBookText: (await import("@/test/fixtures/bookMeasure")).measureFromTable,
}));

/** Renders of the pages, and of the buttons on them by `data-word-key` or `data-verse`. */
const renders = vi.hoisted(() => ({ pages: 0, buttons: new Map<string, number>() }));
vi.mock("@/components/BookPage", async (original) => {
  const actual = await original<typeof BookPageModule>();
  const inner = (actual.BookPage as unknown as { type: (props: object) => React.ReactNode }).type;
  return {
    ...actual,
    BookPage: memo((props: object) => {
      renders.pages++;
      return inner(props);
    }),
  };
});
vi.mock("@/components/Button", async (original) => {
  const actual = await original<typeof ButtonModule>();
  return {
    ...actual,
    Button: (
      props: ButtonModule.ButtonProps & { "data-word-key"?: string; "data-verse"?: string },
    ) => {
      const key = props["data-word-key"] ?? props["data-verse"];
      if (key) renders.buttons.set(key, (renders.buttons.get(key) ?? 0) + 1);
      return actual.Button(props);
    },
  };
});

const book: BibleStructureBook = {
  id: 50,
  testament: "nt",
  nameDe: "Philipper",
  nameEn: "Philippians",
  abbreviationDe: "Phil",
  abbreviationEn: "Phil",
  versesPerChapter: [2, 6],
};

/** Verse v of chapter c: "wort-c-v-1" to "-5"; word ids c*1000 + v*10 + position. */
const verses = (chapter: number) =>
  Array.from({ length: chapter === 1 ? 2 : 6 }, (_, i) => ({
    chapter,
    verse: i + 1,
    words: [1, 2, 3, 4, 5].map((p) => `wort-${chapter}-${i + 1}-${p}`),
  }));
const text: GetBookTextResponse = {
  bibleBookId: 50,
  verses: [...verses(1), ...verses(2)].map((v, i) => ({ hebRefId: i + 1, ...v })),
};
const chapterWords = (chapter: number): GetWordsOfChapterResponse => ({
  bibleBookId: 50,
  chapter,
  words: text.verses
    .filter((v) => v.chapter === chapter)
    .flatMap((v) =>
      v.words.map((word, i) => ({
        id: chapter * 1000 + v.verse * 10 + i + 1,
        verse: v.verse,
        positionInVerse: i + 1,
        wordInContext: word,
      })),
    ),
});

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const style = { quotesDouble: false, bold: false, italic: false, spanCount: 1, bulkTagCount: 0 };
const layer = {
  id: 1,
  name: "Verheißungen",
  mine: true,
  imported: false,
  hidden: false,
  spanCount: 2,
  bulkTagCount: 0,
  styles: [
    { ...style, id: 1, name: "Zusage", sortOrder: 1, box: "pink" },
    { ...style, id: 2, name: "Name", sortOrder: 2, underline: "green", bold: true },
  ],
};
/** Chapter 1: words 2–3 of verse 2 and, bold, word 1 of verse 1. */
const tags = [
  { id: "s1", styleId: 1, german: [{ verse: 2, from: 2, to: 3 }], original: [] },
  { id: "s2", styleId: 2, german: [{ verse: 1, from: 1, to: 1 }], original: [] },
];
const writes: unknown[] = [];

beforeEach(async () => {
  await i18n.changeLanguage("de");
  writes.length = 0;
  renders.pages = 0;
  renders.buttons.clear();
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = new URL(String(input), "http://localhost");
      const path = url.pathname.replace(/^\/api/, "");
      if (path === "/meta-bible/structure") return json({ books: [book] });
      if (path.startsWith("/auth/me"))
        return json({ userId: 1, email: "a@b.c", displayName: "Ada" });
      if (path === "/revision/levels") return json([]);
      if (path === "/elberfelder/bookText/50") return json(text);
      if (path.includes("/spans")) {
        writes.push(init?.body && JSON.parse(String(init.body)));
        const added = {
          id: "s3",
          styleId: 1,
          german: [{ verse: 2, from: 4, to: 5 }],
          original: [],
        };
        return json({ layerId: 1, updatedAt: "", tags: [...tags, added] });
      }
      const tagged = path.match(/^\/colorLayers\/1\/chapter\/50\/(\d+)$/);
      if (tagged) return json({ layerId: 1, updatedAt: "", tags: tagged[1] === "1" ? tags : [] });
      if (path === "/colorLayers") return json({ layers: [layer] });
      const chapter = path.match(/^\/elberfelder\/chapterWords\/bookId\/50\/chapterId\/(\d+)$/);
      if (chapter) return json(chapterWords(Number(chapter[1])));
      return new Response("{}", { status: 404 });
    }),
  );
  Object.defineProperty(document, "fonts", {
    configurable: true,
    value: {
      load: async () => [{}],
      add: () => {},
      addEventListener: () => {},
      removeEventListener: () => {},
    },
  });
  vi.stubGlobal(
    "FontFace",
    class {
      load = async () => undefined;
    },
  );
  setReaderView("book");
});

afterEach(() => {
  cleanup();
  setReaderView("flow");
  act(() => setActiveColorLayer(undefined));
  localStorage.clear();
  vi.unstubAllGlobals();
});

function renderPage() {
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: ["/bible/50/1"] },
  );
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <AuthProvider>
        <ToastProvider>
          <RouterProvider router={router} />
        </ToastProvider>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

const word = (name: string) =>
  screen.findByRole("button", { name: `Grundtext zu „${name}“ anzeigen` });
const surfaces = () => document.querySelectorAll(".book-column > svg");
const changedSince = (before: Map<string, number>) =>
  [...renders.buttons.keys()].filter((k) => renders.buttons.get(k) !== before.get(k));

describe("book view colour layer", () => {
  it("renders only bold words on switching, no page; surfaces and pages are light (render count)", async () => {
    renderPage();
    const bold = await word("wort-1-1-1");
    // both chapters on screen are loaded
    await word("wort-2-1-1");
    let before = new Map(renders.buttons);
    let pages = renders.pages;
    act(() => setActiveColorLayer(1));
    await waitFor(() => expect(surfaces().length).toBeGreaterThan(0));
    await waitFor(() => expect(bold).toHaveClass("tag-bold"));
    expect(changedSince(before)).toEqual([bold.getAttribute("data-word-key")]);
    expect(renders.pages).toBe(pages);
    expect(bold.closest('[data-theme="light"]')).not.toBeNull();
    expect(await screen.findByRole("button", { name: "Legende" })).toBeVisible();

    before = new Map(renders.buttons);
    pages = renders.pages;
    act(() => setActiveColorLayer(undefined));
    expect(changedSince(before)).toEqual([bold.getAttribute("data-word-key")]);
    expect(renders.pages).toBe(pages);
    expect(surfaces()).toHaveLength(0);
    expect(document.querySelector('[data-theme="light"]')).toBeNull();
  });

  it("tags a selection; neither selecting nor the new tag renders a page or another word (render count)", async () => {
    setActiveColorLayer(1);
    renderPage();
    const first = await word("wort-1-2-4");
    const last = await word("wort-1-2-5");
    await word("wort-2-1-1");
    await waitFor(() => expect(surfaces().length).toBeGreaterThan(0));
    const user = userEvent.setup();
    await user.click(first);
    await user.keyboard("{Escape}");
    const pages = renders.pages;
    await user.keyboard("{Shift>}");
    await user.click(first);
    await user.click(last);
    await user.keyboard("{/Shift}");
    const trigger = await screen.findByRole("button", { name: "Farbe" });
    let before = new Map(renders.buttons);
    await user.click(trigger);
    expect(changedSince(before)).toEqual([]);
    // the popup lies outside the page
    const style = screen.getByRole("button", { name: /Zusage/ });
    expect(style.closest(".book-page")).toBeNull();
    before = new Map(renders.buttons);
    await user.click(style);
    await waitFor(() => expect(writes).toHaveLength(1));
    expect(writes[0]).toMatchObject({
      styleId: 1,
      bibleBookId: 50,
      chapter: 1,
      verses: [{ verse: 2, positions: [4, 5] }],
    });
    await waitFor(() => expect(trigger).not.toBeInTheDocument());
    // only the words of the selection lose their marking
    for (const key of changedSince(before)) {
      expect([first, last].map((w) => w.getAttribute("data-word-key"))).toContain(key);
    }
    expect(renders.pages).toBe(pages);
  });
});
