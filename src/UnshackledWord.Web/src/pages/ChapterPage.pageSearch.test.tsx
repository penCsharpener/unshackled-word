import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { SearchOverlay } from "@/components/SearchOverlay";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { resetBookSettings, setBookEdition } from "@/lib/bible/bookSettings";
import { READER_VIEW_KEY, setReaderView } from "@/lib/bible/readerView";
import type {
  BibleStructureBook,
  GetBookTextResponse,
  GetWordsOfChapterResponse,
} from "@/lib/bible/types";
import type { PrintColumns, PrintLayout } from "@/lib/printLayouts/types";
import { resetSearchState, setSearchMark } from "@/lib/search/searchState";
import { ChapterPage } from "./ChapterPage";

vi.mock("@/lib/bible/bookMeasure", async () => ({
  measureBookText: (await import("@/test/fixtures/bookMeasure")).measureFromTable,
}));
vi.mock("@mdxeditor/editor", () => import("@/test/mdxEditorMock"));

const book = (id: number, nameDe: string): BibleStructureBook => ({
  id,
  testament: "nt",
  nameDe,
  nameEn: `${nameDe} (en)`,
  abbreviationDe: nameDe,
  abbreviationEn: nameDe,
  versesPerChapter: [10],
});
const books = [book(49, "Epheser"), book(50, "Philipper"), book(51, "Kolosser")];
const hebRefId = (bookId: number, verse: number) => bookId * 1_000_000 + 1000 + verse;

/** One chapter of 10 verses of 20 words per book; word v.p is named after its book, verse and position. */
const wordsOfVerse = (bookId: number, verse: number) =>
  Array.from({ length: 20 }, (_, i) => `B${bookId}v${verse}w${i + 1}`);
const textOf = (bibleBookId: number): GetBookTextResponse => ({
  bibleBookId,
  verses: Array.from({ length: 10 }, (_, i) => ({
    hebRefId: hebRefId(bibleBookId, i + 1),
    chapter: 1,
    verse: i + 1,
    words: wordsOfVerse(bibleBookId, i + 1),
  })),
});
const chapterWords = (bibleBookId: number): GetWordsOfChapterResponse => ({
  bibleBookId,
  chapter: 1,
  words: textOf(bibleBookId).verses.flatMap((v) =>
    v.words.map((word, i) => ({
      id: bibleBookId * 10_000 + v.verse * 100 + i,
      verse: v.verse,
      positionInVerse: i + 1,
      wordInContext: word,
    })),
  ),
});

const edition: PrintLayout = {
  id: 3,
  name: "Taschenausgabe",
  firstPage: 100,
  lastPage: 105,
  columnsPerPage: 1,
  linesPerColumn: 30,
  columnWidthEm: 24,
  versePerLine: false,
  bookStart: "continuous",
  evenPagesLeft: true,
  openEstimatedPages: false,
  chapterInMargin: false,
  indentParagraphs: false,
  versePerLineChapters: "",
  state: "active",
  isbns: [],
  recordedPages: 0,
  updatedAt: "2026-12-25T10:00:00Z",
};

/** First verse of the pages 100 to 105, counted over the three books: 101 to 103 hold two books each. */
const SHARED = [0, 5, 15, 17, 22, 25];
/** Every page five verses, every book two pages. */
const ALIGNED = [0, 5, 10, 15, 20, 25];
const columnsOf = (starts = SHARED, recorded: number[] = []): PrintColumns => ({
  printLayoutId: 3,
  columns: starts.map((verses, i) => ({
    page: 100 + i,
    column: 1,
    hebRefId: hebRefId(49 + Math.floor(verses / 10), (verses % 10) + 1),
    position: 1,
    estimated: !recorded.includes(100 + i),
  })),
});

let editions: PrintLayout[] = [edition];
let columns = columnsOf();
const calls: string[] = [];
let signedIn = false;
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

function stubFetch() {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const path = new URL(String(input), "http://localhost").pathname.replace(/^\/api/, "");
      calls.push(path);
      if (path === "/references/parse") return json({ references: [], bookCandidates: [] });
      if (path === "/meta-bible/structure") return json({ books });
      if (path.startsWith("/auth/me")) {
        return signedIn
          ? json({ userId: 1, email: "ada@example.org", displayName: "Ada", roles: ["user"] })
          : new Response("", { status: 401 });
      }
      if (path === "/revision/levels") return json([]);
      if (path === "/printLayouts") return json({ printLayouts: editions });
      if (path === "/printLayouts/3/columns") return json(columns);
      const text = path.match(/^\/elberfelder\/bookText\/(\d+)$/);
      if (text) return json(textOf(Number(text[1])));
      const words = path.match(/^\/elberfelder\/chapterWords\/bookId\/(\d+)\/chapterId\/1$/);
      if (words) return json(chapterWords(Number(words[1])));
      if (path.startsWith("/notes/chapter/")) return json({ notes: [] });
      return new Response("{}", { status: 404 });
    }),
  );
}

beforeEach(async () => {
  localStorage.clear();
  resetSearchState();
  await i18n.changeLanguage("de");
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  editions = [edition];
  columns = columnsOf();
  calls.length = 0;
  signedIn = false;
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
  setBookEdition(3);
  stubFetch();
});

afterEach(() => {
  setReaderView("flow");
  resetBookSettings();
  setBookEdition(undefined);
  localStorage.clear();
  vi.unstubAllGlobals();
});

function Reader() {
  const [open, setOpen] = useState(true);
  return (
    <>
      <ChapterPage />
      <SearchOverlay open={open} onClose={() => setOpen(false)} />
    </>
  );
}

function renderPage(entry = "/bible/50/1") {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter([{ path: "/bible/:bookId/:chapter", element: <Reader /> }], {
    initialEntries: [entry],
  });
  render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <AuthProvider>
          <RouterProvider router={router} />
        </AuthProvider>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return router;
}

/** A printed page that can be reached: the hidden page of a spread is left out. */
const page = (number: number) =>
  screen.findByRole("region", { name: new RegExp(`^Seite ${number}:`) });
const bar = () => screen.getByRole("navigation", { name: "Blättern" });
/** All words printed on a page, in order. */
const printed = (region: HTMLElement): string[] => {
  const copy = region.cloneNode(true) as HTMLElement;
  for (const number of copy.querySelectorAll(".book-margin, .book-chapter")) number.remove();
  return copy.textContent?.match(/B\d+v\d+w\d+/g) ?? [];
};
/** The size of the reader's area; jsdom has no layout. */
let area: { width: number; height: number } | undefined;

/** Two columns per page, two or three verses each; page 102 begins with Philipper 1,1. */
const TWO_COLUMNS = [0, 2, 5, 7, 10, 12, 15, 17, 20, 22, 25, 27];
const twoColumns = (recorded: number[]): PrintColumns => ({
  printLayoutId: 3,
  columns: TWO_COLUMNS.map((verses, i) => {
    const number = 100 + Math.floor(i / 2);
    return {
      page: number,
      column: (i % 2) + 1,
      hebRefId: hebRefId(49 + Math.floor(verses / 10), (verses % 10) + 1),
      position: 1,
      estimated: !recorded.includes(number),
    };
  }),
});

beforeEach(() => {
  area = undefined;
  for (const name of ["clientWidth", "clientHeight"] as const) {
    Object.defineProperty(HTMLElement.prototype, name, {
      configurable: true,
      get: () => (name === "clientWidth" ? area?.width : area?.height) ?? 0,
    });
  }
});
afterEach(() => {
  Reflect.deleteProperty(HTMLElement.prototype, "clientWidth");
  Reflect.deleteProperty(HTMLElement.prototype, "clientHeight");
});

const field = () => screen.getByRole("combobox", { name: "Suchbegriffe" });
const result = () => screen.findByRole("region", { name: "Seite einer Druckausgabe" });
const closed = () => expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
const offer = (name: RegExp) => screen.findByRole("button", { name });
const search = async (query: string) => {
  const user = userEvent.setup();
  await user.type(field(), query);
  return user;
};

describe("page search", () => {
  it.each(["p103", "S. 103", "s 103", "Seite 103", "page 103"])(
    "opens a recorded page with Enter: %s",
    async (query) => {
      columns = columnsOf(SHARED, [103]);
      const router = renderPage();
      const user = await search(query);
      await offer(/^Seite 103 öffnen: ab Philipper 1,8$/);
      await user.keyboard("{Enter}");
      await waitFor(closed);
      expect(printed(await page(103))[0]).toBe("B50v8w1");
      expect(bar()).toHaveTextContent("Seite 103, rechts · erfasst");
      expect(router.state.location.pathname).toBe("/bible/50/1");
    },
  );

  it("waits for the answer when Enter comes at once, and switches to the book view", async () => {
    columns = columnsOf(SHARED, [104]);
    setReaderView("flow");
    const router = renderPage();
    await search("p104{Enter}");
    await waitFor(closed);
    expect(printed(await page(104))[0]).toBe("B51v3w1");
    expect(localStorage.getItem(READER_VIEW_KEY)).toBe("book");
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/51/1"));
  });

  it("says that the book view is opened", async () => {
    setReaderView("flow");
    renderPage();
    await search("p104");
    await offer(/^Seite 104 öffnen/);
    expect(await result()).toHaveTextContent("Sie öffnet in der Buchansicht.");
  });

  it("offers an estimated page as 'etwa ab' and opens it on a click only", async () => {
    const router = renderPage();
    const user = await search("p103");
    const button = await offer(/^Seite 103 öffnen: etwa ab Philipper 1,8$/);
    expect(await result()).toHaveTextContent("Taschenausgabe · geschätzt");
    expect(await result()).toHaveTextContent("nur auf Klick");
    await user.keyboard("{Enter}");
    expect(field()).toBeInTheDocument();
    expect(router.state.location.state).toBeNull();
    await user.click(button);
    await waitFor(closed);
    await page(103);
    expect(bar()).toHaveTextContent("Seite 103, rechts · geschätzt");
  });

  it("does not jump later when Enter came before the answer of an estimated page", async () => {
    const router = renderPage();
    await search("p103{Enter}");
    await offer(/etwa ab/);
    expect(field()).toBeInTheDocument();
    expect(router.state.location.state).toBeNull();
  });

  it("opens an estimated page with Enter if the edition allows it, still labelled", async () => {
    editions = [{ ...edition, openEstimatedPages: true }];
    renderPage();
    const user = await search("p103");
    await offer(/etwa ab/);
    await user.keyboard("{Enter}");
    await waitFor(closed);
    await page(103);
    expect(bar()).toHaveTextContent("Seite 103, rechts · geschätzt");
  });

  it("opens the wanted page of the two shown, with its own first verse active", async () => {
    area = { width: 2000, height: 1200 };
    columns = columnsOf(SHARED, [103]);
    const router = renderPage();
    const user = await search("p103");
    await offer(/^Seite 103 öffnen/);
    await user.keyboard("{Enter}");
    await page(103);
    expect(bar()).toHaveTextContent("Seiten 102–103");
    await waitFor(() =>
      expect(router.state.location.state).toMatchObject({ bookAt: { verse: 8, offset: 0 } }),
    );
  });

  it("opens a page that begins in the middle of a verse", async () => {
    const data = columnsOf(ALIGNED, [103]);
    columns = {
      ...data,
      columns: data.columns.map((c) => (c.page === 103 ? { ...c, position: 11 } : c)),
    };
    renderPage("/bible/49/1");
    const user = await search("p103");
    await offer(/ab Philipper 1,6$/);
    await user.keyboard("{Enter}");
    expect(printed(await page(103))[0]).toBe("B50v6w11");
    expect(bar()).toHaveTextContent("Seite 103, rechts");
  });

  it.each([102, 101])("shows exactly page %i on a phone with one column", async (number) => {
    area = { width: 390, height: 700 };
    editions = [{ ...edition, columnsPerPage: 2 }];
    columns = twoColumns([101, 102]);
    renderPage("/bible/51/1");
    const user = await search(`p${number}`);
    await offer(new RegExp(`^Seite ${number} öffnen`));
    await user.keyboard("{Enter}");
    await waitFor(closed);
    const side = number % 2 === 0 ? "links" : "rechts";
    await waitFor(() =>
      expect(bar()).toHaveTextContent(`Seite ${number}, ${side}, Spalte 1 · erfasst`),
    );
    await act(() => new Promise((done) => setTimeout(done, 50)));
    expect(bar()).toHaveTextContent(`Seite ${number}, ${side}, Spalte 1`);
    expect(printed(await page(number))[0]).toBe(number === 102 ? "B50v1w1" : "B49v6w1");
  });

  it("opens another page while the book view shows one of the same Bible book", async () => {
    columns = columnsOf(ALIGNED, [102, 103]);
    renderPage();
    const user = await search("p103");
    await offer(/^Seite 103 öffnen/);
    await user.keyboard("{Enter}");
    expect(printed(await page(103))[0]).toBe("B50v6w1");
  });

  it("shows the top of the page, wherever a page that is too high was scrolled to", async () => {
    columns = columnsOf(SHARED, [103]);
    renderPage();
    await page(101);
    const region = screen.getByRole("region", { name: "Buchseite" });
    region.scrollTop = 250;
    const user = await search("p103");
    await offer(/^Seite 103 öffnen/);
    await user.keyboard("{Enter}");
    await page(103);
    await waitFor(() => expect(region.scrollTop).toBe(0));
  });

  it("says that a page is not one of the edition, and asks for no columns", async () => {
    renderPage();
    const user = await search("p1100");
    expect(await result()).toHaveTextContent(
      "Seite 1100 gibt es in „Taschenausgabe“ nicht: Die Ausgabe hat die Seiten 100 bis 105.",
    );
    await user.keyboard("{Enter}");
    expect(field()).toBeInTheDocument();
  });

  it("says where to choose an edition when none is chosen", async () => {
    setBookEdition(undefined);
    renderPage();
    const user = await search("p103");
    await waitFor(async () => expect(await result()).toHaveTextContent("Seitenaufteilung"));
    await user.keyboard("{Enter}");
    expect(field()).toBeInTheDocument();
  });

  it("says the same when the chosen edition is gone", async () => {
    editions = [];
    renderPage();
    await search("p103");
    await waitFor(async () => expect(await result()).toHaveTextContent("zuerst eine Druckausgabe"));
  });

  it("asks neither the text search nor the reference parser, and marks nothing", async () => {
    setSearchMark(true);
    renderPage();
    await search("p103");
    await offer(/^Seite 103 öffnen/);
    await act(() => new Promise((done) => setTimeout(done, 400)));
    expect(calls.filter((c) => /search|references/.test(c) && !c.includes("vocabulary"))).toEqual(
      [],
    );
  });

  it("leaves references and words to the search as before", async () => {
    renderPage();
    const user = await search("Spr 1");
    await waitFor(() => expect(calls).toContain("/references/parse"));
    expect(screen.queryByRole("region", { name: "Seite einer Druckausgabe" })).toBeNull();
    await user.clear(field());
    await user.type(field(), "Seite an Seite");
    await waitFor(() => expect(calls).toContain("/elberfelder/search/verses"));
    expect(screen.queryByRole("region", { name: "Seite einer Druckausgabe" })).toBeNull();
  });
});
