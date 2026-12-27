import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { BOOK_TEXT_KEY, resetBookSettings, setBookText } from "@/lib/bible/bookSettings";
import { setReaderView } from "@/lib/bible/readerView";
import type { BibleStructureBook, GetBookTextResponse, OriginalText } from "@/lib/bible/types";
import { resetSearchState } from "@/lib/search/searchState";
import { ChapterPage } from "./ChapterPage";

const measure = (text: string) => text.replace(/\p{M}/gu, "").length * 0.5;
vi.mock("@/lib/bible/bookMeasure", () => ({
  measureBookText: (text: string) => measure(text),
  measureOriginalText: () => (text: string) => measure(text),
}));
vi.mock("@mdxeditor/editor", () => import("@/test/mdxEditorMock"));

const VERSES = 150;
const book: BibleStructureBook = {
  id: 19,
  testament: "ot",
  nameDe: "Psalmen",
  nameEn: "Psalms",
  abbreviationDe: "Ps",
  abbreviationEn: "Ps",
  versesPerChapter: [VERSES],
};
const numbers = Array.from({ length: VERSES }, (_, i) => i + 1);
const hebRefId = (verse: number) => 19_001_000 + verse;
const german: GetBookTextResponse = {
  bibleBookId: 19,
  verses: numbers.map((verse) => ({
    hebRefId: hebRefId(verse),
    chapter: 1,
    verse,
    words: Array.from({ length: 12 }, (_, i) => `v${verse}w${i + 1}`),
  })),
};
/** Verse 3 has no original text. */
const original: OriginalText = {
  bibleBookId: 19,
  text: "original",
  language: "hebrew",
  verses: numbers.map((verse) => ({
    hebRefId: hebRefId(verse),
    ids: [],
    words: verse === 3 ? [] : [`א${verse}\u05BE`, `ב${verse}`, `ג${verse}¶`],
  })),
};

let originalStatus = 200;
let release: (() => void) | undefined;
const calls: string[] = [];
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

beforeEach(async () => {
  localStorage.clear();
  resetSearchState();
  await i18n.changeLanguage("de");
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  originalStatus = 200;
  release = undefined;
  calls.length = 0;
  Object.defineProperty(document, "fonts", {
    configurable: true,
    value: {
      load: vi.fn(async (font: string) => {
        calls.push(font);
        return [{}];
      }),
      add: () => {},
    },
  });
  setReaderView("book");
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const path = new URL(String(input), "http://localhost").pathname.replace(/^\/api/, "");
      calls.push(path);
      if (path === "/meta-bible/structure") return json({ books: [book] });
      if (path.startsWith("/auth/me")) return new Response("", { status: 401 });
      if (path === "/revision/levels") return json([]);
      if (path === "/elberfelder/bookText/19") return json(german);
      if (path.startsWith("/elberfelder/chapterWords/")) {
        return json({ bibleBookId: 19, chapter: 1, words: [] });
      }
      if (path === "/originalText/19") {
        if (release) await new Promise<void>((resolve) => (release = resolve));
        return json(original, originalStatus);
      }
      if (path.startsWith("/notes/chapter/")) return json({ notes: [] });
      return new Response("{}", { status: 404 });
    }),
  );
});

afterEach(() => {
  setReaderView("flow");
  setBookText("de");
  resetBookSettings();
  localStorage.clear();
  vi.unstubAllGlobals();
});

function renderPage(entry = "/bible/19/1") {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: [entry] },
  );
  return render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <AuthProvider>
          <RouterProvider router={router} />
        </AuthProvider>
      </ToastProvider>
    </QueryClientProvider>,
  );
}

const choice = (name: string) =>
  within(screen.getByRole("group", { name: "Text der Seite" })).getByRole("button", { name });
/** The column holding an original word (the second of its verse). */
const column = (word: string) =>
  Array.from(document.querySelectorAll(".book-line"))
    .find((line) => line.textContent?.split(/[ \u05BE]/).includes(word))
    ?.closest(".book-column");
const shows = (word: string, lang: string) =>
  waitFor(() => expect(column(word)).toHaveAttribute("lang", lang));
const position = () =>
  screen.getByRole("navigation", { name: "Blättern" }).querySelector("[aria-live]")?.textContent;

describe("ChapterPage, original text in the book view", () => {
  it("switches between the texts, keeps page and active verse, and stores the choice", async () => {
    const user = userEvent.setup();
    renderPage("/bible/19/1#v120");
    const active = () => document.querySelector(".book-number[aria-current]")?.textContent;
    await waitFor(() => expect(active()).toBe("120"));
    const before = position();
    expect(before).not.toBe("Seite 1, links");
    expect(choice("Deutsch")).toHaveAttribute("aria-pressed", "true");
    expect(calls.some((c) => c.includes("Hebrew") || c.startsWith("/originalText"))).toBe(false);

    await user.click(choice("Grundtext"));
    await shows("ב120", "he");
    expect(column("ב120")).toHaveAttribute("dir", "rtl");
    expect(calls.some((c) => c.includes("Noto Serif Hebrew"))).toBe(true);
    expect(position()).toBe(before);
    expect(active()).toBe("120");
    expect(localStorage.getItem(BOOK_TEXT_KEY)).toBe('"original"');
    expect(document.querySelector(".book-page")?.textContent).not.toContain("¶");
    expect(column("v120w2")).toBeUndefined();

    // the key goes on to the next text, after the LXX back to the first
    fireEvent.keyDown(window, { key: "t" });
    expect(choice("LXX")).toHaveAttribute("aria-pressed", "true");
    fireEvent.keyDown(window, { key: "t" });
    await shows("v120w2", "de");
    expect(position()).toBe(before);
    expect(active()).toBe("120");
    expect(localStorage.getItem(BOOK_TEXT_KEY)).toBeNull();
    fireEvent.keyDown(window, { key: "t", ctrlKey: true });
    expect(choice("Deutsch")).toHaveAttribute("aria-pressed", "true");
  });

  it("selects a verse by its number and shows a dash for one without text", async () => {
    localStorage.setItem(BOOK_TEXT_KEY, '"original"');
    const user = userEvent.setup();
    renderPage();
    await shows("ב1", "he");
    expect(screen.getByTitle("Zu diesem Vers gibt es keinen Grundtext")).toHaveTextContent("–");
    const number = screen.getByRole("button", { name: "Vers 3" });
    expect(number.closest(".book-missing")).not.toBeNull();
    await user.click(number);
    await waitFor(() => expect(number).toHaveAttribute("aria-current", "true"));
  });

  it("shows the German page while the original text is loading", async () => {
    localStorage.setItem(BOOK_TEXT_KEY, '"original"');
    release = () => undefined;
    renderPage();
    await shows("v1w2", "de");
    expect(screen.getByText("Der Grundtext wird geladen …")).toBeInTheDocument();
    release();
    await shows("ב1", "he");
    expect(screen.queryByText("Der Grundtext wird geladen …")).not.toBeInTheDocument();
  });

  it("keeps the German page after an error and offers another try", async () => {
    originalStatus = 500;
    const user = userEvent.setup();
    renderPage();
    await shows("v1w2", "de");
    await user.click(choice("Grundtext"));
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Der Grundtext konnte nicht geladen werden. Die Seite zeigt den deutschen Text.",
    );
    await shows("v1w2", "de");
    originalStatus = 200;
    await user.click(screen.getByRole("button", { name: "Erneut versuchen" }));
    await shows("ב1", "he");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});
