import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { memo } from "react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type * as BookPageModule from "@/components/BookPage";
import type * as ButtonModule from "@/components/Button";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { setReaderView } from "@/lib/bible/readerView";
import { type SpeakerSetting, setSpeakerSetting } from "@/lib/bible/speakerSetting";
import type {
  BibleStructureBook,
  GetBookTextResponse,
  GetSpeakerChapterResponse,
  GetWordsOfChapterResponse,
} from "@/lib/bible/types";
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

const paul = { id: 1, key: "paul", nameDe: "Paulus", nameEn: "Paul", colorRank: 0 };
const church = { id: 2, key: "church", nameDe: "Gemeinde", nameEn: "Church", colorRank: 1 };
const god = { id: 3, key: "god", nameDe: "Gott", nameEn: "God", colorRank: 8 };

/** Chapter 1: Paulus (colour 1) and the church (2); chapter 2: God (1, the colour of Paulus) and the church. */
const speakers = (chapter: number): GetSpeakerChapterResponse => ({
  bibleBookId: 50,
  chapter,
  speakers: [chapter === 1 ? paul : god, church],
  german: [
    { verse: 1, from: 1, to: 2, speakerId: chapter === 1 ? 1 : 3, origin: "source" },
    { verse: 2, from: 3, to: 3, speakerId: 2, alternatives: [3], origin: "source" },
  ],
  original: [],
});

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const asked: string[] = [];

function stubFetch() {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const path = new URL(String(input), "http://localhost").pathname.replace(/^\/api/, "");
      asked.push(path);
      if (path === "/meta-bible/structure") return json({ books: [book] });
      if (path.startsWith("/auth/me")) return new Response("", { status: 401 });
      if (path === "/revision/levels") return json([]);
      if (path === "/elberfelder/bookText/50") return json(text);
      const spoken = path.match(/^\/speakers\/chapter\/50\/(\d+)$/);
      if (spoken) return json(speakers(Number(spoken[1])));
      const chapter = path.match(/^\/elberfelder\/chapterWords\/bookId\/50\/chapterId\/(\d+)$/);
      if (chapter) return json(chapterWords(Number(chapter[1])));
      return new Response("{}", { status: 404 });
    }),
  );
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
  stubFetch();
  asked.length = 0;
  renders.pages = 0;
  renders.buttons.clear();
  Object.defineProperty(document, "fonts", {
    configurable: true,
    value: { load: async () => [{}], add: () => {} },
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
  setReaderView("flow");
  setSpeakerSetting("off");
  localStorage.clear();
  vi.unstubAllGlobals();
});

function renderPage(entry: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: [entry] },
  );
  render(
    <QueryClientProvider client={client}>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  return router;
}

const word = (name: string) =>
  screen.findByRole("button", { name: `Grundtext zu „${name}“ anzeigen` });
const detail = () => screen.queryByRole("dialog", { name: /^Grundtext zu „/ });

const choose = (setting: SpeakerSetting) => act(() => setSpeakerSetting(setting));
const spokenRequests = () => asked.filter((path) => path.startsWith("/speakers/"));
const colorOf = (name: string) =>
  screen
    .getByRole("button", { name: `Grundtext zu „${name}“ anzeigen` })
    .getAttribute("data-speaker");
const layout = () => document.querySelector(".book-layout");
const changedSince = (before: Map<string, number>) =>
  [...renders.buttons.keys()].filter((k) => renders.buttons.get(k) !== before.get(k)).sort();
const legend = () => screen.getByRole("button", { name: /^Sprecher/ });

describe("speaker colours in the book view", () => {
  it("renders only the words that get a speaker, and nothing on switching (render count)", async () => {
    renderPage("/bible/50/1");
    await word("wort-2-2-3");
    expect(spokenRequests()).toHaveLength(0);
    expect(layout()).not.toHaveAttribute("data-speakers");
    expect(screen.queryByRole("button", { name: /^Sprecher/ })).not.toBeInTheDocument();

    const pages = renders.pages;
    let before = new Map(renders.buttons);
    choose("all");
    await waitFor(() => expect(colorOf("wort-2-2-3")).toBe("2"));
    expect(renders.pages).toBe(pages);
    expect(changedSince(before)).toEqual(["b1011", "b1012", "b1023", "b2011", "b2012", "b2023"]);
    expect(colorOf("wort-1-1-1")).toBe("1");
    expect(colorOf("wort-2-1-1")).toBe("1");
    expect(colorOf("wort-1-1-3")).toBeNull();
    expect(spokenRequests().sort()).toEqual(["/speakers/chapter/50/1", "/speakers/chapter/50/2"]);

    before = new Map(renders.buttons);
    choose("jesus");
    expect(layout()).toHaveAttribute("data-speakers", "jesus");
    choose("off");
    expect(layout()).not.toHaveAttribute("data-speakers");
    choose("all");
    expect(renders.pages).toBe(pages);
    expect(changedSince(before)).toEqual([]);
    expect(spokenRequests()).toHaveLength(2);
  });

  it("names both chapters in one legend, with a number only where it is needed", async () => {
    const user = userEvent.setup();
    setSpeakerSetting("all");
    renderPage("/bible/50/1");
    await word("wort-2-2-3");
    await waitFor(() => expect(legend()).toHaveAccessibleName("Sprecher (3)"));
    await user.click(legend());
    const names = () =>
      [...document.querySelectorAll(".speaker-popover li")].map((e) => e.textContent);
    expect(names()).toEqual(["Paulus (1)", "Gemeinde", "Gott (2)"]);
    await user.keyboard("{Escape}");
    expect(document.querySelector(".speaker-popover")).toBeNull();
    expect(legend()).toHaveFocus();
  });

  it("asks with the colours off only once a word is opened, and names its speaker", async () => {
    const user = userEvent.setup();
    renderPage("/bible/50/1");
    await word("wort-2-2-3");
    expect(spokenRequests()).toHaveLength(0);
    await user.click(await word("wort-2-2-3"));
    const open = detail() as HTMLElement;
    await waitFor(() => expect(open).toHaveTextContent("Sprecher:Gemeinde"));
    expect(open).toHaveTextContent("unsicher, auch: Gott");
    expect(open.querySelector(".speaker-dot")).toBeNull();
    expect(spokenRequests()).toEqual(["/speakers/chapter/50/2"]);
  });
});
