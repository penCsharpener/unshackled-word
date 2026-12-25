import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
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
import type { Note } from "@/lib/notes/api";
import { resetSearchState } from "@/lib/search/searchState";
import { ChapterPage } from "./ChapterPage";

vi.mock("@/lib/bible/bookMeasure", async () => ({
  measureBookText: (await import("@/test/fixtures/bookMeasure")).measureFromTable,
}));
vi.mock("@mdxeditor/editor", () => import("@/test/mdxEditorMock"));

/** Renders of the word and number buttons of the pages. */
const renders = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/Button", async (original) => {
  const actual = await original<typeof ButtonModule>();
  return {
    ...actual,
    Button: (
      props: ButtonModule.ButtonProps & { "data-word-key"?: string; "data-verse"?: string },
    ) => {
      const key = props["data-word-key"] ?? props["data-verse"];
      if (key) renders.set(key, (renders.get(key) ?? 0) + 1);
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

/** Verse v of chapter c: "w-c-v-1" and "-2", so several verses start in one line; word ids c*1000 + v*10 + p. */
const verses = (chapter: number) =>
  Array.from({ length: chapter === 1 ? 2 : 6 }, (_, i) => ({
    chapter,
    verse: i + 1,
    words: [1, 2].map((p) => `w-${chapter}-${i + 1}-${p}`),
  }));
const text: GetBookTextResponse = {
  bibleBookId: 50,
  verses: [...verses(1), ...verses(2)].map((v, i) => ({ hebRefId: i + 1, ...v })),
};
const chapterWords = (chapter: number): GetWordsOfChapterResponse => ({
  bibleBookId: 50,
  chapter,
  words: verses(chapter).flatMap((v) =>
    v.words.map((word, i) => ({
      id: chapter * 1000 + v.verse * 10 + i + 1,
      verse: v.verse,
      positionInVerse: i + 1,
      wordInContext: word,
    })),
  ),
});

const note = (id: string, anchor: Partial<Note["anchor"]>, body: string): Note => ({
  id,
  anchor: { kind: "chapter", bookId: 50, chapter: 2, ...anchor },
  anchorState: "ok",
  bodyMarkdown: body,
  bodyLinked: body,
  visibility: "private",
  publicState: "none",
  isOwn: true,
  authorDisplayName: "Ada",
  createdAt: "2026-11-22T10:00:00Z",
});
const NOTES = [
  note("c", {}, "Zum Kapitel"),
  note("v", { kind: "verse", startVerse: 2 }, "Zum Vers"),
  note("w", { kind: "words", startVerse: 3, startPosition: 2, quotedText: "w-2-3-2" }, "Zum Wort"),
];

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const puts: { verses: number[]; read: boolean }[] = [];

function stubFetch({ roles, notes = [] }: { roles?: string[]; notes?: Note[] }) {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = new URL(String(input), "http://localhost");
      const path = url.pathname.replace(/^\/api/, "");
      if (path === "/meta-bible/structure") return json({ books: [book] });
      if (path.startsWith("/auth/me")) {
        return roles
          ? json({ userId: 1, email: "a@b.c", displayName: "Ada", roles })
          : new Response("", { status: 401 });
      }
      if (path === "/revision/levels") return json([]);
      if (path === "/elberfelder/bookText/50") return json(text);
      const words = path.match(/^\/elberfelder\/chapterWords\/bookId\/50\/chapterId\/(\d+)$/);
      if (words) return json(chapterWords(Number(words[1])));
      if (path === "/notes/chapter/50/2") return json({ notes });
      if (path.startsWith("/notes/chapter/")) return json({ notes: [] });
      if (path.startsWith("/reading/chapter/50/")) {
        if (init?.method !== "PUT") return json({ passId: 7, passName: "1", verses: [] });
        const body = JSON.parse(String(init.body));
        puts.push(body);
        return json({ passId: 7, changed: body.verses });
      }
      if (path === "/elberfelder/search/verses/chapter/50/2") {
        return json({ verses: [{ verse: 4, positions: [2] }], total: 1 });
      }
      if (path === "/elberfelder/search/verses/neighbours") return json({});
      if (path === "/elberfelder/chapterCrossReferences/bookId/50/chapterId/2") {
        const reference = {
          bibleBookId: 50,
          chapter: 1,
          verse: 1,
          word: { state: "ok", startPosition: 2 },
        };
        return json({
          bibleBookId: 50,
          chapter: 2,
          verses: [{ verse: 1, references: [reference] }],
        });
      }
      return new Response("{}", { status: 404 });
    }),
  );
}

beforeEach(async () => {
  localStorage.clear();
  resetSearchState();
  await i18n.changeLanguage("de");
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  puts.length = 0;
  renders.clear();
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
  stubFetch({});
});

afterEach(() => {
  setReaderView("flow");
  localStorage.clear();
  resetSearchState();
  vi.unstubAllGlobals();
  window.umami = undefined;
});

function renderPage(entry = "/bible/50/2") {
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

/** A wide window: the word detail is the card beside the book, with everything on it. */
const wide = () =>
  vi.stubGlobal("matchMedia", (query: string) => ({
    matches: query.includes("min-width"),
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
const word = (name: string) =>
  screen.findByRole("button", { name: `Grundtext zu „${name}“ anzeigen` });
const number = (key: string) => document.querySelector(`[data-verse="${key}"]`) as HTMLElement;
const ticked = (key: string) => number(key).getAttribute("aria-pressed");
const flowView = () => waitFor(() => expect(document.querySelector("#v1")).toBeInTheDocument());

describe("search marks and linked passage in the book view", () => {
  it("highlights the passage of a link", async () => {
    renderPage("/bible/50/2?v=3-4");
    await waitFor(async () => expect((await word("w-2-3-1")).className).toContain("book-passage"));
    expect((await word("w-2-4-2")).className).toContain("bg-mark-passage");
    expect((await word("w-2-5-1")).className).not.toContain("book-passage");
    expect(number("2:3")).toHaveAttribute("aria-current", "true");
  });

  it("marks the matches of the search and shows the chip", async () => {
    localStorage.setItem("uw.search.query", "w-2-4-2");
    localStorage.setItem("uw.search.tab", "verses");
    localStorage.setItem("uw.search.mark", "true");
    resetSearchState();
    renderPage();
    expect(await screen.findByTestId("search-mark-bar")).toHaveTextContent("w-2-4-2");
    await waitFor(async () =>
      expect((await word("w-2-4-2")).className).toContain("bg-mark-search"),
    );
    expect((await word("w-2-4-1")).className).not.toContain("bg-mark-search");
  });
});

describe("TSK word links in the book view", () => {
  it("underlines the linked word and highlights it while its reference is hovered", async () => {
    const user = userEvent.setup();
    renderPage();
    await word("w-2-1-1");
    await user.click(screen.getByRole("button", { name: "Verweise" }));
    await waitFor(async () => expect(await word("w-2-1-2")).toHaveAttribute("data-tsk-link"));
    expect((await word("w-2-1-2")).className).toContain("decoration-dotted");
    const link = await within(screen.getByRole("dialog")).findByRole("link", {
      name: "Philipper 1,1",
    });
    await user.hover(link);
    await waitFor(async () =>
      expect((await word("w-2-1-2")).className).toContain("bg-mark-linked"),
    );
  });
});

describe("notes in the book view", () => {
  it("has markers in the margin and opens the overlay at them", async () => {
    const user = userEvent.setup();
    stubFetch({ roles: [], notes: NOTES });
    renderPage();
    const marker = await screen.findByRole("button", { name: "Notiz zu Vers 2 öffnen" });
    expect(marker.closest(".book-margin")).not.toBeNull();
    for (const name of ["Notiz zu Philipper 2 öffnen", "Notiz zu „w-2-3-2“ öffnen"]) {
      expect(screen.getByRole("button", { name }).closest(".book-margin")).not.toBeNull();
    }
    expect((await word("w-2-3-2")).parentElement).toHaveClass("book-line");
    await user.click(marker);
    expect(await screen.findByRole("dialog")).toHaveTextContent("Zum Vers");
  });

  it("opens the note of a `?note=` link", async () => {
    stubFetch({ roles: [], notes: NOTES });
    renderPage("/bible/50/2?note=w#v3");
    expect(await screen.findByRole("dialog")).toHaveTextContent("Zum Wort");
  });

  it("writes a note on selected words, on the verse of a word and on the chapter", async () => {
    const user = userEvent.setup();
    stubFetch({ roles: [] });
    wide();
    renderPage();
    await user.click(await word("w-2-1-1"));
    await user.keyboard("{Escape}{Shift>}");
    await user.click(await word("w-2-1-2"));
    await user.keyboard("{/Shift}");
    expect((await word("w-2-1-1")).className).toContain("bg-mark-note");
    await user.click(screen.getByRole("button", { name: "Notiz" }));
    expect(await screen.findByRole("dialog")).toHaveTextContent("Philipper 2,1");
    await user.keyboard("{Escape}");

    await user.click(await word("w-2-3-1"));
    await user.click(screen.getByRole("button", { name: "Notiz zu diesem Vers" }));
    const overlay = await screen.findByRole("dialog", { name: /Philipper 2,3/ });
    await user.click(within(overlay).getByRole("button", { name: "Schließen" }));
    await user.keyboard("{Escape}");

    await user.click(screen.getByRole("button", { name: "Kapitelmenü" }));
    await user.click(screen.getByRole("menuitem", { name: "Notiz zum Kapitel" }));
    expect(await screen.findByRole("dialog")).toHaveTextContent("Philipper 2");
  });
});

describe("reading ticks in the book view", () => {
  it("ticks by the margin number, also where verses share a line, and keeps the pages still", async () => {
    const user = userEvent.setup();
    stubFetch({ roles: [] });
    renderPage();
    await waitFor(() => expect(ticked("2:3")).toBe("false"));
    await word("w-2-1-1");
    const shared = [...document.querySelectorAll(".book-verses")].find(
      (e) => e.querySelectorAll("button").length > 1,
    ) as HTMLElement;
    const [first, second] = [...shared.querySelectorAll("button")].map(
      (b) => b.getAttribute("data-verse") as string,
    );
    renders.clear();
    await user.click(number(second as string));
    await waitFor(() => expect(puts).toHaveLength(1));
    expect(puts[0]).toMatchObject({ verses: [Number(second?.split(":")[1])], read: true });
    expect(ticked(second as string)).toBe("true");
    expect(ticked(first as string)).toBe("false");
    // only the ticked number, and the one the resume line moves to or from
    expect([...renders.keys()].filter((k) => !k.startsWith("2:"))).toEqual([]);
    expect(renders.has(first as string)).toBe(false);
    // verse 1 is the chapter number
    expect(number("2:1").closest(".book-chapter")).not.toBeNull();
    await user.click(number("2:1"));
    await waitFor(() => expect(ticked("2:1")).toBe("true"));
    // the same verses are read in the running text
    setReaderView("flow");
    await flowView();
    expect(puts.map((p) => p.verses)).toEqual([[Number(second?.split(":")[1])], [1]]);
  });

  it("chooses the verse by the number without reading progress", async () => {
    const user = userEvent.setup();
    stubFetch({});
    renderPage();
    await word("w-2-1-1");
    expect(number("2:4")).not.toHaveAttribute("aria-pressed");
    await user.click(number("2:4"));
    await waitFor(() => expect(number("2:4")).toHaveAttribute("aria-current", "true"));
  });
});

describe("editors from the book view", () => {
  it("opens the mapping editor of the word's verse in the running text", async () => {
    const user = userEvent.setup();
    stubFetch({ roles: ["Admin"] });
    wide();
    const router = renderPage();
    await user.click(await word("w-2-3-1"));
    await user.click(await screen.findByRole("button", { name: /Zuordnung bearbeiten/ }));
    await flowView();
    await waitFor(() => expect(document.querySelector("#mapping-v3")).toBeInTheDocument());
    expect(router.state.location.hash).toBe("#v3");
  });

  it("opens the revision of the active verse and 'KI neu' from the chapter menu", async () => {
    const user = userEvent.setup();
    stubFetch({ roles: ["Admin"] });
    renderPage("/bible/50/2#v4");
    await word("w-2-4-1");
    await user.click(screen.getByRole("button", { name: "Kapitelmenü" }));
    await user.click(screen.getByRole("menuitem", { name: "Aktiven Vers überarbeiten" }));
    await flowView();
    await waitFor(() => expect(document.querySelector("#revision-v4")).toBeInTheDocument());
  });

  it("opens 'KI neu' for the chapter in the running text", async () => {
    const user = userEvent.setup();
    stubFetch({ roles: ["Admin"] });
    renderPage();
    await word("w-2-1-1");
    await user.click(screen.getByRole("button", { name: "Kapitelmenü" }));
    await user.click(screen.getByRole("menuitem", { name: "KI neu zuordnen …" }));
    await flowView();
    expect(await screen.findByRole("dialog")).toBeInTheDocument();
  });

  it("offers no link mode in the study sheet", async () => {
    const user = userEvent.setup();
    stubFetch({ roles: ["Admin"] });
    renderPage();
    await word("w-2-1-1");
    await user.click(screen.getByRole("button", { name: "Verweise" }));
    await screen.findByRole("dialog");
    expect(screen.queryByRole("switch", { name: /Verknüpfen/ })).not.toBeInTheDocument();
  });
});

describe("chapter-open in the book view", () => {
  it("is sent once per chapter shown, also when the view changes", async () => {
    const spy = vi.fn();
    window.umami = { track: spy };
    stubFetch({});
    const router = renderPage();
    await word("w-2-1-1");
    const opened = () => spy.mock.calls.filter(([name]) => name === "chapter-open");
    expect(opened()).toEqual([["chapter-open", { testament: "nt" }]]);
    setReaderView("flow");
    await flowView();
    expect(opened()).toHaveLength(1);
    await router.navigate("/bible/50/1");
    await waitFor(() => expect(opened()).toHaveLength(2));
  });
});
