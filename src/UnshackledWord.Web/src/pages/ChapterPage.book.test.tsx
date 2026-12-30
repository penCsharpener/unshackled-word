import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { resetBookSettings } from "@/lib/bible/bookSettings";
import { READER_VIEW_KEY, setReaderView } from "@/lib/bible/readerView";
import type { BibleStructureBook, GetBookTextResponse } from "@/lib/bible/types";
import { ChapterPage } from "./ChapterPage";

vi.mock("@/lib/bible/bookMeasure", async () => ({
  measureBookText: (await import("@/test/fixtures/bookMeasure")).measureFromTable,
}));

const book = (id: number, nameDe: string, chapters: number): BibleStructureBook => ({
  id,
  testament: "nt",
  nameDe,
  nameEn: nameDe,
  abbreviationDe: nameDe,
  abbreviationEn: nameDe,
  versesPerChapter: Array<number>(chapters).fill(20),
});
const books = [book(50, "Philipper", 4), book(51, "Kolosser", 4)];

/** Four chapters of 20 verses of 20 words: several pages. */
const textOf = (bibleBookId: number): GetBookTextResponse => ({
  bibleBookId,
  verses: [1, 2, 3, 4].flatMap((chapter) =>
    Array.from({ length: 20 }, (_, i) => ({
      hebRefId: bibleBookId * 1_000_000 + chapter * 1000 + i + 1,
      chapter,
      verse: i + 1,
      words: Array<string>(20).fill(`Wort${chapter}`),
    })),
  ),
});

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

function stubFetch() {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const path = new URL(String(input), "http://localhost").pathname.replace(/^\/api/, "");
      if (path === "/meta-bible/structure") return json({ books });
      if (path.startsWith("/auth/me")) return new Response("", { status: 401 });
      if (path === "/revision/levels") return json([]);
      const bookText = path.match(/^\/elberfelder\/bookText\/(\d+)$/);
      if (bookText) return json(textOf(Number(bookText[1])));
      return new Response("{}", { status: 404 });
    }),
  );
}

const load = vi.fn<() => Promise<unknown[]>>();
const faceLoad = vi.fn(async () => undefined);

beforeEach(async () => {
  await i18n.changeLanguage("de");
  stubFetch();
  load.mockReset().mockResolvedValue([{}]);
  faceLoad.mockClear();
  Object.defineProperty(document, "fonts", { configurable: true, value: { load, add: vi.fn() } });
  vi.stubGlobal(
    "FontFace",
    class {
      load = faceLoad;
    },
  );
});

afterEach(() => {
  setReaderView("flow");
  resetBookSettings();
  localStorage.clear();
  vi.unstubAllGlobals();
  vi.resetModules();
});

function renderPage(entry: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    {
      initialEntries: [entry],
    },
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

const page = () => screen.findByRole("region", { name: /^Seite \d+:/ });
const next = () => screen.getByRole("button", { name: "Weiterblättern" });
const previous = () => screen.getByRole("button", { name: "Zurückblättern" });
const pageName = () => screen.getByRole("region", { name: /^Seite \d+:/ }).ariaLabel ?? "";

describe("ChapterPage in the book view", () => {
  // first in this file: the font promise of the module is still unset
  it("shows an error with retry when the font does not load, and no page", async () => {
    load.mockRejectedValue(new Error("offline"));
    setReaderView("book");
    renderPage("/bible/50/1");
    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Schrift der Buchansicht");
    expect(screen.queryByRole("region", { name: /^Seite/ })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Erneut versuchen" }));
    expect(await page()).toBeInTheDocument();
    expect(faceLoad).toHaveBeenCalledTimes(2);
  });

  it("switches from running text to the book and back, and remembers the choice", async () => {
    const user = userEvent.setup();
    renderPage("/bible/50/1");
    await user.click(await screen.findByRole("button", { name: "Ansicht" }));
    expect(screen.getByRole("menuitemradio", { name: "Fließtext" })).toBeChecked();
    await user.click(screen.getByRole("menuitemradio", { name: "Buch" }));
    expect(await page()).toHaveTextContent("Philipper");
    expect(localStorage.getItem(READER_VIEW_KEY)).toBe("book");
    await user.click(screen.getByRole("button", { name: "Ansicht" }));
    await user.click(screen.getByRole("menuitemradio", { name: "Fließtext" }));
    expect(screen.queryByRole("region", { name: /^Seite \d+:/ })).not.toBeInTheDocument();
    expect(localStorage.getItem(READER_VIEW_KEY)).toBe("flow");
  });

  it("turns pages and keeps the address at the chapter of the page", async () => {
    const user = userEvent.setup();
    setReaderView("book");
    const router = renderPage("/bible/50/1");
    await page();
    expect(previous()).toBeDisabled(); // the first page of the first book
    const chapters = new Set<string>();
    while (!pageName().includes("– 4,20")) {
      const before = pageName();
      await user.click(next());
      await waitFor(() => expect(pageName()).not.toBe(before));
      const shown = pageName().match(/Philipper (\d+),/)?.[1];
      chapters.add(router.state.location.pathname);
      // the page begins in the chapter of its first verse or one before it
      expect(Number(router.state.location.pathname.split("/").at(-1))).toBeGreaterThanOrEqual(
        Number(shown),
      );
      expect(router.state.historyAction).toBe("REPLACE");
    }
    expect(chapters.size).toBeGreaterThan(1);
    const last = pageName();
    await user.click(next());
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/51/1"));
    await waitFor(() => expect(pageName()).toContain("Seite 1: Kolosser 1,1"));
    await user.click(previous());
    await waitFor(() => expect(pageName()).toBe(last));
    expect(router.state.location.pathname).toMatch(/^\/bible\/50\/\d$/);
  });

  it("opens the page where the chapter of the address starts", async () => {
    setReaderView("book");
    const router = renderPage("/bible/50/3");
    await page();
    expect(screen.getByText("3", { selector: ".book-chapter button" })).toBeInTheDocument();
    // choosing another chapter opens its page
    await router.navigate("/bible/50/1");
    await waitFor(() => expect(pageName()).toContain("Seite 1:"));
  });

  it("lays out one column of 40 lines, verse by verse, and finds the same pages again", async () => {
    const user = userEvent.setup();
    setReaderView("book");
    renderPage("/bible/50/3");
    await page();
    const before = pageName();
    await user.click(screen.getByRole("button", { name: "Ansicht" }));
    await user.click(screen.getByRole("button", { name: "Weitere Einstellungen …" }));
    await user.selectOptions(screen.getByLabelText("Spalten je Seite:"), "1");
    const lines = screen.getByLabelText("Zeilen je Spalte (30–70)");
    await user.clear(lines);
    await user.type(lines, "40{Enter}");
    await user.click(screen.getByRole("switch", { name: "Jeder Vers auf neuer Zeile" }));
    await user.keyboard("{Escape}");
    const columns = () =>
      document.querySelector(".book-page")?.querySelectorAll(".book-column") ?? [];
    expect(columns()).toHaveLength(1);
    expect(columns()[0]?.querySelectorAll(".book-line")).not.toHaveLength(0);
    expect(document.querySelector(".book-line [aria-hidden]")).toBeNull(); // no asterisks
    // the chapter of the address is still on screen
    expect(screen.getByText("3", { selector: ".book-chapter button" })).toBeInTheDocument();
    const after = pageName();
    expect(after).not.toBe(before);
    const text = document.querySelector(".book-strip")?.textContent;

    cleanup();
    renderPage("/bible/50/3");
    await page();
    expect(pageName()).toBe(after);
    expect(document.querySelector(".book-strip")?.textContent).toBe(text);
  });
});
