import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import {
  BOOK_EDITION_KEY,
  resetBookSettings,
  setBookEdition,
  setBookText,
} from "@/lib/bible/bookSettings";
import { setReaderView } from "@/lib/bible/readerView";
import type {
  BibleStructureBook,
  GetBookTextResponse,
  GetWordsOfChapterResponse,
} from "@/lib/bible/types";
import type { PrintColumns, PrintLayout } from "@/lib/printLayouts/types";
import { resetSearchState } from "@/lib/search/searchState";
import { ChapterPage } from "./ChapterPage";

vi.mock("@/lib/bible/bookMeasure", async () => ({
  measureBookText: (await import("@/test/fixtures/bookMeasure")).measureFromTable,
  measureOriginalText: () => (text: string) => text.length * 0.5,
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
/** Two Greek words per verse, mapped to its first and its last German word. */
const originalWords = (bookId: number, verse: number) =>
  [0, 1].map((at) => ({
    id: bookId * 100 + verse * 2 + at,
    original: `ω${bookId}.${verse}.${at}`,
  }));
const originalText = (bibleBookId: number) => ({
  bibleBookId,
  text: "original",
  language: "greek",
  verses: textOf(bibleBookId).verses.map((v) => ({
    hebRefId: v.hebRefId,
    ids: originalWords(bibleBookId, v.verse).map((w) => w.id),
    words: originalWords(bibleBookId, v.verse).map((w) => w.original),
    links: [
      [1, 0],
      [20, 1],
    ],
  })),
});
const chapterOriginals = (bibleBookId: number) => ({
  bibleBookId,
  chapter: 1,
  language: "greek",
  verses: textOf(bibleBookId).verses.map(({ verse }) => ({
    verse,
    words: originalWords(bibleBookId, verse).map((w, i) => ({ ...w, position: i + 1 })),
    links: originalWords(bibleBookId, verse).map((w, i) => ({
      germanId: bibleBookId * 10_000 + verse * 100 + i * 19,
      originalId: w.id,
    })),
  })),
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
      const original = path.match(/^\/originalText\/(\d+)$/);
      if (original) return json(originalText(Number(original[1])));
      const originals = path.match(/^\/elberfelder\/chapterOriginals\/bookId\/(\d+)\//);
      if (originals) return json(chapterOriginals(Number(originals[1])));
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
  setBookText("de");
  resetBookSettings();
  setBookEdition(undefined);
  localStorage.clear();
  vi.unstubAllGlobals();
});

function renderPage(entry = "/bible/50/1") {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: [entry] },
  );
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
const word = (name: string) =>
  screen.findByRole("button", { name: `Grundtext zu „${name}“ anzeigen` });
const bar = () => screen.getByRole("navigation", { name: "Blättern" });
const next = () => screen.getByRole("button", { name: "Weiterblättern" });
const previous = () => screen.getByRole("button", { name: "Zurückblättern" });
/** All words printed on a page, in order. */
const printed = (region: HTMLElement): string[] => {
  const copy = region.cloneNode(true) as HTMLElement;
  for (const number of copy.querySelectorAll(".book-margin, .book-chapter")) number.remove();
  return copy.textContent?.match(/B\d+v\d+w\d+/g) ?? [];
};
const span = (region: HTMLElement) => {
  const words = printed(region);
  return [words[0], words[words.length - 1], words.length];
};

describe("book view with a printed edition", () => {
  it("shows the pages of the edition with their numbers, across the books on them", async () => {
    const router = renderPage();
    // Philipper 1,1 stands in the middle of page 101, after Epheser 6–10
    const shared = await page(101);
    expect(span(shared)).toEqual(["B49v6w1", "B50v5w20", 200]);
    expect(shared).toHaveAccessibleName("Seite 101: Epheser 1,6 – Philipper 1,5");
    expect(shared.querySelector("h2")).toHaveTextContent("Philipper");
    expect(bar()).toHaveTextContent("Seite 101, rechts · geschätzt");
    expect(router.state.location.pathname).toBe("/bible/50/1");
    // the reader's own page does not apply
    expect(shared.querySelector<HTMLElement>(".book-column")?.parentElement).toBe(shared);
    expect(shared.style.getPropertyValue("--book-column-w")).toBe("24");
    expect(await word("B50v1w1")).toBeInTheDocument();
    // the other book's words are words too
    expect(await word("B49v6w1")).not.toHaveAttribute("data-word-key");
  });

  it("offers to record the shown page, only when signed in", async () => {
    renderPage();
    await page(101);
    expect(screen.queryByRole("link", { name: "Seite erfassen" })).not.toBeInTheDocument();
    cleanup();
    signedIn = true;
    const user = userEvent.setup();
    renderPage();
    await page(101);
    const link = () => screen.getByRole("link", { name: "Seite erfassen" });
    await waitFor(() => expect(link()).toHaveAttribute("href", "/edit/print-layouts/3/101"));
    await user.click(next());
    await waitFor(() => expect(link()).toHaveAttribute("href", "/edit/print-layouts/3/102"));
  });

  it("turns over book borders without losing a word", async () => {
    const user = userEvent.setup();
    const router = renderPage();
    const seen = [...printed(await page(101))];
    await user.click(next());
    seen.push(...printed(await page(102)));
    await user.click(next());
    seen.push(...printed(await page(103)));
    expect(router.state.location.pathname).toBe("/bible/50/1");
    // page 103 shares the end of Philipper with Kolosser; the next one is Kolosser only
    await user.click(next());
    seen.push(...printed(await page(104)));
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/51/1"));
    await user.click(next());
    seen.push(...printed(await page(105)));
    expect(next()).toBeDisabled();
    // back to the very first page, a right one that stands alone
    for (let number = 104; number >= 100; number--) {
      await user.click(previous());
      const at = await page(number);
      if (number === 100) seen.unshift(...printed(at));
    }
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/49/1"));
    expect(previous()).toBeDisabled();
    const all = [49, 50, 51].flatMap((id) => textOf(id).verses.flatMap((v) => v.words));
    expect(seen).toEqual(all);
  });

  it("opens another book of a shared page with a click on one of its words", async () => {
    const user = userEvent.setup();
    const router = renderPage();
    await page(101);
    await user.click(await word("B49v7w3"));
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/49/1"));
    await waitFor(async () =>
      expect(await word("B49v7w3")).toHaveAttribute("data-word-key", expect.any(String)),
    );
    await waitFor(async () =>
      expect(await word("B49v7w3")).toHaveAttribute("aria-expanded", "true"),
    );
    // the same page stays open
    expect(await page(101)).toBeInTheDocument();
  });

  it("opens an original word of another book whose verse began on the page before", async () => {
    // page 102, on another spread than 101, begins in the middle of Epheser 1,9
    columns = columnsOf([0, 3, 8, 15, 22, 25]);
    for (const column of columns.columns) if (column.page === 102) column.position = 11;
    setBookText("original");
    const user = userEvent.setup();
    const router = renderPage();
    await page(102);
    const original = () =>
      [...document.querySelectorAll<HTMLElement>('[data-original-id="4919"]')].find(
        (element) => !element.closest("[inert]"),
      ) as HTMLElement;
    await waitFor(() => expect(original()).toHaveTextContent("ω49.9.1"));
    // the shown part is reported after its painting: the words of the open book are linked then
    await waitFor(() =>
      expect(document.querySelector('[data-original-id="5002"]')).toHaveAttribute("data-word-key"),
    );
    await user.click(original());
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/49/1"));
    await waitFor(() => expect(original()).toHaveAttribute("aria-expanded", "true"));
    expect(screen.getAllByRole("dialog")[0]).toHaveTextContent("Epheser 1,9");
    expect(await page(102)).toBeInTheDocument();
  });

  it("tells recorded pages from estimated ones and follows the side of even pages", async () => {
    editions = [{ ...edition, evenPagesLeft: false }];
    columns = columnsOf(ALIGNED, [102, 103]);
    const user = userEvent.setup();
    renderPage();
    await page(102);
    expect(bar()).toHaveTextContent("Seite 102, rechts · erfasst");
    await user.click(next());
    await page(103);
    expect(bar()).toHaveTextContent("Seite 103, links · erfasst");
    await user.click(next());
    await page(104);
    expect(bar()).toHaveTextContent("Seite 104, rechts · geschätzt");
  });

  it("keeps the choice for the next visit and leaves the free layout without it", async () => {
    renderPage();
    await page(101);
    cleanup();
    expect(localStorage.getItem(BOOK_EDITION_KEY)).toBe("3");
    renderPage();
    expect(await page(101)).toBeInTheDocument();
    cleanup();
    setBookEdition(undefined);
    calls.length = 0;
    renderPage();
    const first = await page(1);
    expect(span(first)[0]).toBe("B50v1w1");
    expect(screen.queryByText(/geschätzt|erfasst/)).not.toBeInTheDocument();
    expect(calls.filter((c) => c.startsWith("/printLayouts"))).toEqual([]);
  });

  it.each([
    ["no longer listed", () => (editions = [])],
    ["rejected", () => (editions = [{ ...edition, state: "rejected" }])],
  ])("falls back to the free layout with a notice when the edition is %s", async (_, change) => {
    change();
    const user = userEvent.setup();
    renderPage();
    expect(span(await page(1))[0]).toBe("B50v1w1");
    expect(screen.getByText(/nicht mehr verfügbar/)).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Verstanden" }));
    expect(localStorage.getItem(BOOK_EDITION_KEY)).toBeNull();
    expect(screen.queryByText(/nicht mehr verfügbar/)).not.toBeInTheDocument();
  });

  it("falls back when the columns answer that the edition is gone", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async (input: RequestInfo | URL) => {
        const path = new URL(String(input), "http://localhost").pathname.replace(/^\/api/, "");
        if (path === "/meta-bible/structure") return json({ books });
        if (path === "/revision/levels") return json([]);
        if (path === "/printLayouts") return json({ printLayouts: [edition] });
        if (path === "/elberfelder/bookText/50") return json(textOf(50));
        return new Response("", { status: path.startsWith("/auth") ? 401 : 404 });
      }),
    );
    renderPage();
    expect(span(await page(1))[0]).toBe("B50v1w1");
    expect(screen.getByText(/nicht mehr verfügbar/)).toBeInTheDocument();
  });

  it("keeps a column that is too long: every word stays, the page grows", async () => {
    editions = [{ ...edition, linesPerColumn: 10 }];
    renderPage();
    const shared = await page(101);
    expect(span(shared)).toEqual(["B49v6w1", "B50v5w20", 200]);
    const column = shared.querySelector<HTMLElement>(".book-column") as HTMLElement;
    expect(column.style.getPropertyValue("--book-tracking")).toBe("-0.036");
    const lines = column.querySelectorAll(".book-line").length;
    expect(lines).toBeGreaterThan(10);
    expect(Number(shared.style.getPropertyValue("--book-page-h"))).toBeGreaterThan(
      2.8 + lines * 1.25 + 1.7,
    );
  });
});
