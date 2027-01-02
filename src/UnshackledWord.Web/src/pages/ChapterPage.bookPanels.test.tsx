import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { memo } from "react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type * as BookPageModule from "@/components/BookPage";
import type * as ButtonModule from "@/components/Button";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { setReaderView } from "@/lib/bible/readerView";
import type {
  BibleStructureBook,
  GetBookTextResponse,
  GetWordsOfChapterResponse,
} from "@/lib/bible/types";
import { ChapterPage } from "./ChapterPage";
import type * as PaneModule from "./chapter/VerseListPane";

vi.mock("@/lib/bible/bookMeasure", async () => ({
  measureBookText: (await import("@/test/fixtures/bookMeasure")).measureFromTable,
}));

/** Renders of the pages, the lists, and of the verse number of every row of a list. */
const renders = vi.hoisted(() => ({ pages: 0, lists: 0, rows: new Map<string, number>() }));
type Memo = { type: (props: object) => React.ReactNode };
vi.mock("@/components/BookPage", async (original) => {
  const actual = await original<typeof BookPageModule>();
  const inner = (actual.BookPage as unknown as Memo).type;
  return {
    ...actual,
    BookPage: memo((props: object) => {
      renders.pages++;
      return inner(props);
    }),
  };
});
vi.mock("./chapter/VerseListPane", async (original) => {
  const actual = await original<typeof PaneModule>();
  const inner = (actual.VerseListPane as unknown as Memo).type;
  return {
    ...actual,
    VerseListPane: memo((props: object) => {
      renders.lists++;
      return inner(props);
    }),
  };
});
vi.mock("@/components/Button", async (original) => {
  const actual = await original<typeof ButtonModule>();
  return {
    ...actual,
    Button: (props: ButtonModule.ButtonProps & { "data-row-number"?: number }) => {
      const key = props["data-row-number"];
      if (key !== undefined) renders.rows.set(`${key}`, (renders.rows.get(`${key}`) ?? 0) + 1);
      return actual.Button(props);
    },
  };
});

/** Verses per chapter and words per verse of the stubbed book. */
let shape = { chapters: [2, 6], words: 2 };
const book = (): BibleStructureBook => ({
  id: 50,
  testament: "nt",
  nameDe: "Philipper",
  nameEn: "Philippians",
  abbreviationDe: "Phil",
  abbreviationEn: "Phil",
  versesPerChapter: shape.chapters,
});

const range = (length: number) => Array.from({ length }, (_, i) => i + 1);
const wordId = (chapter: number, verse: number, position: number) =>
  chapter * 100_000 + verse * 100 + position;
const verses = (chapter: number) =>
  range(shape.chapters[chapter - 1] ?? 0).map((verse) => ({
    chapter,
    verse,
    words: range(shape.words).map((p) => `w-${chapter}-${verse}-${p}`),
  }));
const text = (): GetBookTextResponse => ({
  bibleBookId: 50,
  verses: range(shape.chapters.length)
    .flatMap(verses)
    .map((v, i) => ({ hebRefId: i + 1, ...v })),
});
const chapterWords = (chapter: number): GetWordsOfChapterResponse => ({
  bibleBookId: 50,
  chapter,
  words: verses(chapter).flatMap((v) =>
    v.words.map((word, i) => ({
      id: wordId(chapter, v.verse, i + 1),
      verse: v.verse,
      positionInVerse: i + 1,
      wordInContext: word,
      strongs: `G${v.verse * 10 + i}`,
    })),
  ),
});
/** Original words g-c-v-p, each linked to the German word at its place. */
const originals = (chapter: number) => ({
  bibleBookId: 50,
  chapter,
  language: "greek",
  verses: verses(chapter).map((v) => ({
    verse: v.verse,
    words: v.words.map((_, i) => ({
      id: wordId(chapter, v.verse, i + 1),
      position: i + 1,
      original: `g-${chapter}-${v.verse}-${i + 1}`,
    })),
    links: v.words.map((_, i) => ({
      germanId: wordId(chapter, v.verse, i + 1),
      originalId: wordId(chapter, v.verse, i + 1),
    })),
  })),
});
/** In every verse of chapter 2 the first word depends on the second. */
const syntax = (chapter: number) => ({
  bibleBookId: 50,
  chapter,
  language: "greek",
  verses: verses(chapter).map((v) => ({
    hebRefId: v.verse,
    verse: v.verse,
    words: [
      {
        stepWordId: wordId(chapter, v.verse, 1),
        relation: "det",
        head: {
          stepWordId: wordId(chapter, v.verse, 2),
          bibleBookId: 50,
          chapter,
          verse: v.verse,
          form: "x",
        },
      },
      { stepWordId: wordId(chapter, v.verse, 2), relation: "v" },
    ],
  })),
});
/** Verse 1 of each chapter refers to Philippians 1,1 from its second word. */
const references = (chapter: number) => ({
  bibleBookId: 50,
  chapter,
  verses: [
    {
      verse: 1,
      references: [
        { bibleBookId: 50, chapter: 1, verse: 1, word: { state: "ok", startPosition: 2 } },
      ],
    },
  ],
});

/** Every verse is similar to Philippians 1,1 by its first word. */
const similar = (chapter: number) => ({
  bibleBookId: 50,
  chapter,
  verses: verses(chapter).map((v) => ({
    hebRefId: v.verse,
    bibleBookId: 50,
    chapter,
    verse: v.verse,
    hits: [
      {
        hebRefId: 1,
        bibleBookId: 50,
        chapter: 1,
        verse: 1,
        text: "w-1-1-1 w-1-1-2",
        score: 1,
        rank: 1,
        sharedCount: 1,
        phraseCount: 0,
        shared: [],
        phrases: [],
        targetPositions: [1],
        sourcePositions: [1],
      },
    ],
  })),
});

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const asked: string[] = [];

function stubFetch() {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const path = new URL(String(input), "http://localhost").pathname.replace(/^\/api/, "");
      asked.push(path);
      if (path === "/meta-bible/structure") return json({ books: [book()] });
      if (path.startsWith("/auth/me")) return new Response("", { status: 401 });
      if (path === "/revision/levels") return json([]);
      if (path === "/elberfelder/bookText/50") return json(text());
      const chapter = Number(path.match(/\d+$/)?.[0]);
      if (path.includes("/chapterWords/")) return json(chapterWords(chapter));
      if (path.includes("/chapterOriginals/")) return json(originals(chapter));
      if (path.includes("/syntax/chapter/")) return json(syntax(chapter));
      if (path.includes("/chapterCrossReferences/")) return json(references(chapter));
      if (path.includes("/similarVerses/")) return json(similar(chapter));
      return new Response("{}", { status: 404 });
    }),
  );
}

/** A window of `rem` rem width. */
const width = (rem: number) =>
  vi.stubGlobal("matchMedia", (query: string) => ({
    matches: rem >= Number(/min-width: ([\d.]+)rem/.exec(query)?.[1] ?? Number.POSITIVE_INFINITY),
    addEventListener: () => {},
    removeEventListener: () => {},
  }));

class FakeHighlight {
  priority = 0;
  readonly ranges: Range[];
  constructor(...ranges: Range[]) {
    this.ranges = ranges;
  }
}
const highlights = new Map<string, FakeHighlight>();

beforeEach(async () => {
  localStorage.clear();
  await i18n.changeLanguage("de");
  shape = { chapters: [2, 6], words: 2 };
  stubFetch();
  width(120);
  asked.length = 0;
  renders.pages = 0;
  renders.lists = 0;
  renders.rows.clear();
  highlights.clear();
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
  localStorage.clear();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

function renderPage(entry = "/bible/50/2") {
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

const left = () => screen.getByRole("complementary", { name: "Randspalte" });
const right = () => screen.getByRole("complementary", { name: "Rechte Randspalte" });
const panels = () => screen.queryAllByRole("complementary");
const row = (panel: HTMLElement, verse: string) =>
  within(panel).getByRole("button", { name: `Philipper ${verse}` });
const current = (panel: HTMLElement) =>
  [...panel.querySelectorAll("[data-row][aria-current]")].map((e) => e.getAttribute("data-row"));
const pageNumber = (key: string) => document.querySelector(`[data-verse="${key}"]`) as HTMLElement;
const marked = () =>
  [...document.querySelectorAll("[data-verse][aria-current]")].map((e) =>
    e.getAttribute("data-verse"),
  );
const greek = async (name: string) =>
  within(await screen.findByRole("complementary", { name: "Randspalte" })).findByRole("button", {
    name: new RegExp(`^${name}[:,]`),
  });
const word = (name: string) =>
  screen.findByRole("button", { name: `Grundtext zu „${name}“ anzeigen` });
const toggle = (side: "Linke" | "Rechte") =>
  screen.getByRole("button", { name: `${side} Spalte ein- oder ausblenden` });

describe("side panels of the book view", () => {
  it("lists the verses of the page on both sides from 120rem, one panel from 80rem, none below", async () => {
    renderPage();
    await greek("g-2-6-1");
    expect(panels()).toHaveLength(2);
    expect(within(left()).getAllByRole("listitem")).toHaveLength(8);
    expect(
      within(left())
        .getAllByRole("tab")
        .map((tab) => tab.textContent),
    ).toHaveLength(2);
    await waitFor(() =>
      expect(within(right()).getAllByRole("link", { name: "Philipper 1,1" })).toHaveLength(2),
    );
  });

  it("has one panel with all tools from 80rem", async () => {
    width(80);
    renderPage();
    await greek("g-2-1-1");
    expect(panels()).toHaveLength(1);
    expect(
      within(left())
        .getAllByRole("tab")
        .map((tab) => tab.textContent),
    ).toEqual(["Grundtext", "Satzbau", "Verweise", "Ähnlich", "Orte"]);
  });

  it("has no panel below 80rem", async () => {
    width(64);
    renderPage();
    await word("w-2-1-1");
    expect(panels()).toHaveLength(0);
  });

  it("marks a verse on both sides and scrolls the lists to it", async () => {
    const user = userEvent.setup();
    // every row is 100 high and the list shows two of them
    vi.spyOn(HTMLElement.prototype, "offsetTop", "get").mockImplementation(function (
      this: HTMLElement,
    ) {
      const item = this.closest("[data-row]");
      return item ? [...(item.parentElement?.children ?? [])].indexOf(item) * 100 : 0;
    });
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(100);
    vi.spyOn(HTMLElement.prototype, "clientHeight", "get").mockReturnValue(200);
    renderPage("/bible/50/1");
    await greek("g-2-6-1");
    const list = () => left().querySelector(".book-list") as HTMLElement;
    // on the page
    await user.click(pageNumber("2:5"));
    await waitFor(() => expect(current(left())).toEqual(["2005"]));
    expect(current(right())).toEqual(["2005"]);
    await waitFor(() => expect(list().scrollTop).toBe(600));
    // in a panel, by its number
    await user.click(row(right(), "2,2"));
    await waitFor(() => expect(marked()).toEqual(["2:2"]));
    expect(current(left())).toEqual(["2002"]);
    await waitFor(() => expect(list().scrollTop).toBe(300));
  });

  it("marks the verse of a clicked original word on the page and opens its German word", async () => {
    const user = userEvent.setup();
    const router = renderPage("/bible/50/1");
    await user.click(await greek("g-2-3-2"));
    await waitFor(() => expect(marked()).toEqual(["2:3"]));
    expect(router.state.location.pathname).toBe("/bible/50/2");
    expect(await word("w-2-3-2")).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("dialog")).toHaveTextContent("Philipper 2,3");
  });

  it("marks the original words of a hovered German word and the other way round", async () => {
    const user = userEvent.setup();
    renderPage();
    const original = await greek("g-2-4-1");
    await user.hover(await word("w-2-4-1"));
    await waitFor(() => expect(original.className).toContain("bg-mark-linked"));
    await user.unhover(await word("w-2-4-1"));
    await user.hover(original);
    expect((await word("w-2-4-1")).className).toContain("bg-mark-linked");
  });

  it("underlines words with cross references and marks those of a hovered one", async () => {
    const user = userEvent.setup();
    renderPage();
    await waitFor(async () => expect(await word("w-1-1-2")).toHaveAttribute("data-tsk-link"));
    expect(await word("w-2-1-2")).toHaveAttribute("data-tsk-link");
    const [, second] = within(right()).getAllByRole("link", { name: "Philipper 1,1" });
    await user.hover(second as HTMLElement);
    await waitFor(async () =>
      expect((await word("w-2-1-2")).className).toContain("bg-mark-linked"),
    );
    expect((await word("w-1-1-2")).className).not.toContain("bg-mark-linked");
  });

  it("highlights the German words of the syntax roles", async () => {
    vi.stubGlobal("Highlight", FakeHighlight);
    vi.stubGlobal("CSS", { highlights });
    localStorage.setItem("uw.reader.left", "syntax");
    const user = userEvent.setup();
    renderPage();
    await user.hover(await greek("g-2-3-1"));
    await waitFor(() =>
      expect(highlights.get("syntax-head")?.ranges.map((r) => r.toString())).toEqual(["w-2-3-2"]),
    );
  });

  it("gives the room of a hidden panel to the book; the word detail then opens as the sheet", async () => {
    const user = userEvent.setup();
    renderPage();
    await greek("g-2-1-1");
    const layout = () => document.querySelector(".book-layout") as HTMLElement;
    await user.click(await word("w-2-1-1"));
    expect(screen.getByRole("dialog").closest("[data-flyout]")).toHaveAttribute(
      "data-flyout",
      "over-right",
    );
    await user.keyboard("{Escape}");
    await user.click(toggle("Rechte"));
    expect(layout()).toHaveAttribute("data-columns", "left");
    await user.click(await word("w-2-1-1"));
    expect(document.querySelector("[data-study-sheet]")).toBeInTheDocument();
    await user.keyboard("{Escape}");
    await user.click(toggle("Linke"));
    expect(layout()).toHaveAttribute("data-columns", "none");
    expect(panels()).toHaveLength(0);
  });

  it("shows the similar verses of the active verse in full and marks a hovered one's words", async () => {
    width(80);
    localStorage.setItem("uw.reader.left", "similar");
    const user = userEvent.setup();
    renderPage();
    const panel = await screen.findByRole("complementary", { name: "Randspalte" });
    await waitFor(() =>
      expect(within(panel).getAllByRole("button", { name: /^Philipper 1,1\./ })).toHaveLength(7),
    );
    await user.click(row(panel, "2,3"));
    const link = await within(panel).findByRole("link", { name: "Philipper 1,1" });
    expect(within(panel).getAllByRole("link")).toHaveLength(1);
    await user.hover(link);
    await waitFor(async () =>
      expect((await word("w-2-3-1")).className).toContain("bg-mark-linked"),
    );
    expect((await word("w-2-4-1")).className).not.toContain("bg-mark-linked");
  });

  it("re-renders only the two rows concerned when a verse is chosen (render count)", async () => {
    const user = userEvent.setup();
    renderPage();
    await greek("g-2-6-1");
    await within(right()).findAllByRole("link");
    await user.click(row(left(), "2,2"));
    await waitFor(() => expect(marked()).toEqual(["2:2"]));
    const before = new Map(renders.rows);
    const { pages, lists } = renders;
    await user.click(row(left(), "2,4"));
    await waitFor(() => expect(marked()).toEqual(["2:4"]));
    const changed = [...renders.rows].filter(([key, count]) => count !== before.get(key));
    // in each of the two panels the row that loses the mark and the one that gets it
    expect(changed.map(([key, count]) => [key, count - (before.get(key) ?? 0)]).sort()).toEqual([
      ["2002", 2],
      ["2004", 2],
    ]);
    expect(renders.pages).toBe(pages);
    expect(renders.lists).toBe(lists);
  });

  it("follows the turned page and loads only the chapters on screen", async () => {
    shape = { chapters: [20, 20, 20, 20], words: 20 };
    const user = userEvent.setup();
    renderPage("/bible/50/1");
    await greek("g-1-1-1");
    const rows = () =>
      [...left().querySelectorAll("[data-row]")].map((e) => e.getAttribute("data-row"));
    const chaptersOf = (keys: (string | null)[]) =>
      new Set(keys.map((key) => `${Math.floor(Number(key) / 1000)}`));
    const fetched = () =>
      new Set(
        asked.filter((p) => p.includes("/chapterOriginals/")).map((p) => p.match(/\d+$/)?.[0]),
      );
    const first = rows();
    expect(first[0]).toBe("1001");
    expect(fetched()).toEqual(chaptersOf(first));
    await user.click(screen.getByRole("button", { name: "Weiterblättern" }));
    await waitFor(() => expect(rows()[0]).not.toBe("1001"));
    // the first verse that starts on the new page is the active one
    expect(rows()).toContain(current(left())[0]);
    expect(Number(current(left())[0])).toBeGreaterThanOrEqual(Number(first.at(-1)));
    expect(fetched()).toEqual(chaptersOf([...first, ...rows()]));
    expect(fetched().has("4")).toBe(false);
  });
});
