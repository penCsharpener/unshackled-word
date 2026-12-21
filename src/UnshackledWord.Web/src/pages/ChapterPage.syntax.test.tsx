import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { READER_LEFT_KEY } from "@/lib/bible/readerSettings";
import { resetSyntaxArcMode, SYNTAX_ARCS_KEY } from "@/lib/bible/syntaxArcs";
import type { GetChapterOriginalsResponse, GetSyntaxChapterResponse } from "@/lib/bible/types";
import { fixtureBooks } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";

vi.mock("@mdxeditor/editor", () => import("@/test/mdxEditorMock"));

// Render counters. ChapterPage calls `useReaderSettings` once per render, a verse row calls `useSyntaxMarks` once per
// render, and a word cell renders one `Button` carrying `data-syntax-word-id`.
const counts = vi.hoisted(() => ({
  page: 0,
  rows: new Map<number, number>(),
  cells: new Map<number, number>(),
}));
vi.mock("@/lib/bible/readerSettings", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/lib/bible/readerSettings")>();
  return {
    ...actual,
    useReaderSettings: () => {
      counts.page += 1;
      return actual.useReaderSettings();
    },
  };
});
vi.mock("@/lib/bible/syntaxHover", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/lib/bible/syntaxHover")>();
  return {
    ...actual,
    useSyntaxMarks: (store: Parameters<typeof actual.useSyntaxMarks>[0], verse: number) => {
      counts.rows.set(verse, (counts.rows.get(verse) ?? 0) + 1);
      return actual.useSyntaxMarks(store, verse);
    },
  };
});
vi.mock("@/components/Button", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/Button")>();
  return {
    ...actual,
    Button: (props: Parameters<typeof actual.Button>[0] & { "data-syntax-word-id"?: number }) => {
      const id = props["data-syntax-word-id"];
      if (id !== undefined) counts.cells.set(id, (counts.cells.get(id) ?? 0) + 1);
      return actual.Button(props);
    },
  };
});

const target = (stepWordId: number | undefined, chapter: number, verse: number, form: string) => ({
  stepWordId,
  bibleBookId: 66,
  chapter,
  verse,
  form,
});

// Rev 1:1 ὁ → θεὸς → ἔδωκεν, 1:2 ἐμαρτύρησεν, 1:3 αὐτοῦ refers to θεὸς of 1:1
const syntax: GetSyntaxChapterResponse = {
  bibleBookId: 66,
  chapter: 1,
  language: "greek",
  verses: [
    {
      hebRefId: 66001001,
      verse: 1,
      words: [
        { stepWordId: 11, relation: "det", head: target(12, 1, 1, "θεὸς") },
        { stepWordId: 12, relation: "s", head: target(13, 1, 1, "ἔδωκεν") },
        {
          stepWordId: 13,
          relation: "v",
          subjectRefs: [target(9999, 2, 5, "Ἰησοῦς")],
        },
      ],
    },
    { hebRefId: 66001002, verse: 2, words: [{ stepWordId: 21, relation: "v" }] },
    {
      hebRefId: 66001003,
      verse: 3,
      words: [
        {
          stepWordId: 31,
          relation: "gen",
          head: target(32, 1, 3, "λόγον"),
          referents: [target(12, 1, 1, "θεὸς")],
        },
        { stepWordId: 32, relation: "v" },
      ],
    },
  ],
};

const originals: GetChapterOriginalsResponse = {
  bibleBookId: 66,
  chapter: 1,
  language: "greek",
  verses: [
    {
      verse: 1,
      words: [
        { id: 11, position: 1, original: "ὁ" },
        { id: 12, position: 2, original: "θεὸς" },
        { id: 13, position: 3, original: "ἔδωκεν" },
      ],
      links: [
        { germanId: 101, originalId: 12 },
        { germanId: 102, originalId: 13 },
      ],
    },
    { verse: 2, words: [{ id: 21, position: 1, original: "ἐμαρτύρησεν" }], links: [] },
    {
      verse: 3,
      words: [
        { id: 31, position: 1, original: "αὐτοῦ" },
        { id: 32, position: 2, original: "λόγον" },
      ],
      links: [{ germanId: 301, originalId: 31 }],
    },
  ],
};

const german = (id: number, verse: number, position: number, text: string) => ({
  id,
  verse,
  positionInVerse: position,
  wordInContext: text,
});

function stubFetch(syntaxResponse: GetSyntaxChapterResponse = syntax) {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.includes("/meta-bible/structure"))
        return new Response(JSON.stringify({ books: fixtureBooks }));
      if (url.includes("/auth/me")) return new Response("", { status: 401 });
      if (url.includes("/revision/levels")) return new Response(JSON.stringify([]));
      if (url.includes("/syntax/chapter/")) return new Response(JSON.stringify(syntaxResponse));
      if (url.includes("/chapterOriginals/")) return new Response(JSON.stringify(originals));
      if (url.includes("/chapterCrossReferences/") || url.includes("/similarVerses/"))
        return new Response(JSON.stringify({ verses: [] }));
      return new Response(
        JSON.stringify({
          bibleBookId: 66,
          chapter: 1,
          words: [
            german(101, 1, 1, "Gott"),
            german(102, 1, 2, "gab"),
            german(201, 2, 1, "bezeugte"),
            german(301, 3, 1, "seiner"),
          ],
        }),
      );
    }),
  );
}

function renderAt(path: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: [path] },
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

class FakeHighlight {
  priority = 0;
  readonly ranges: Range[];
  constructor(...ranges: Range[]) {
    this.ranges = ranges;
  }
}
const highlights = new Map<string, FakeHighlight>();
const highlighted = (name: string) =>
  (highlights.get(name)?.ranges ?? []).map((range) => range.toString());

beforeEach(async () => {
  counts.page = 0;
  counts.rows.clear();
  counts.cells.clear();
  highlights.clear();
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  localStorage.setItem(READER_LEFT_KEY, "syntax");
  localStorage.removeItem(SYNTAX_ARCS_KEY);
  resetSyntaxArcMode();
  vi.stubGlobal("Highlight", FakeHighlight);
  vi.stubGlobal("CSS", { highlights });
  vi.stubGlobal(
    "matchMedia",
    (query: string) =>
      ({
        matches: !query.includes("reduced-motion"),
        media: query,
        addEventListener: () => {},
        removeEventListener: () => {},
      }) as unknown as MediaQueryList,
  );
  await i18n.changeLanguage("de");
});
afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
  localStorage.removeItem(SYNTAX_ARCS_KEY);
  resetSyntaxArcMode();
});

const wordBtn = (text: string) => screen.getByRole("button", { name: new RegExp(`^${text},`) });
const rendersOf = (map: Map<number, number>, key: number) => map.get(key) ?? 0;

describe("ChapterPage syntax panel (0033.5f)", () => {
  it("lights up the head and its German word when ὁ is hovered", async () => {
    stubFetch();
    renderAt("/bible/66/1");
    const user = userEvent.setup();
    await user.hover(await screen.findByRole("button", { name: /^ὁ,/ }));
    // the German words and their mapping load after the Greek ones: wait for the state, not for time
    await waitFor(() => {
      expect(wordBtn("ὁ").className).toContain("bg-mark-linked");
      expect(wordBtn("θεὸς").className).toContain("bg-mark-same");
      // the German word mapped to θεὸς carries the head highlight, ὁ itself has no German word
      expect(highlighted("syntax-head")).toEqual(["Gott"]);
    });
    expect(highlighted("syntax-self")).toEqual([]);
    await user.unhover(wordBtn("ὁ"));
    expect(highlights.size).toBe(0);
  });

  it("renders only the hovered verse row and the cells whose role changes, never the page", async () => {
    stubFetch();
    renderAt("/bible/66/1");
    const user = userEvent.setup();
    await screen.findByRole("button", { name: /^ὁ,/ });
    await waitFor(() => expect(counts.rows.get(3)).toBeGreaterThan(0));
    // let the chapter settle (arc measuring, late queries)
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 50));
    });

    const page = counts.page;
    expect(page).toBeGreaterThan(0); // the counter works
    const rows = new Map(counts.rows);
    const cells = new Map(counts.cells);
    await user.hover(wordBtn("ὁ"));

    expect(counts.page).toBe(page);
    expect(rendersOf(counts.rows, 1)).toBeGreaterThan(rendersOf(rows, 1));
    expect(rendersOf(counts.rows, 2)).toBe(rendersOf(rows, 2));
    expect(rendersOf(counts.rows, 3)).toBe(rendersOf(rows, 3));
    // only ὁ (self) and θεὸς (head) change their role
    const changed = [11, 12, 13, 21, 31, 32].filter(
      (id) => rendersOf(counts.cells, id) !== rendersOf(cells, id),
    );
    expect(changed).toEqual([11, 12]);
  });

  it("flips the arcs toggle without re-rendering the page and remembers the choice", async () => {
    stubFetch();
    renderAt("/bible/66/1");
    const user = userEvent.setup();
    await screen.findByRole("button", { name: /^ὁ,/ });
    await waitFor(() => expect(counts.rows.get(3)).toBeGreaterThan(0));
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 50));
    });
    const all = screen.getByRole("button", { name: "Bögen: alle" });
    const onHover = screen.getByRole("button", { name: "Bögen: beim Zeigen" });
    expect(all.getAttribute("aria-pressed")).toBe("true");

    const page = counts.page;
    await user.click(onHover);
    expect(counts.page).toBe(page);
    expect(onHover.getAttribute("aria-pressed")).toBe("true");
    expect(all.getAttribute("aria-pressed")).toBe("false");
    expect(localStorage.getItem(SYNTAX_ARCS_KEY)).toBe("hover");

    await user.click(all);
    expect(counts.page).toBe(page);
    expect(localStorage.getItem(SYNTAX_ARCS_KEY)).toBe("all");
  });

  it("renders the verses of both ends when a word refers to another verse", async () => {
    stubFetch();
    renderAt("/bible/66/1");
    const user = userEvent.setup();
    await screen.findByRole("button", { name: /^αὐτοῦ,/ });
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 50));
    });
    const page = counts.page;
    const rows = new Map(counts.rows);

    await user.hover(wordBtn("αὐτοῦ"));

    expect(counts.page).toBe(page);
    expect(rendersOf(counts.rows, 3)).toBeGreaterThan(rendersOf(rows, 3));
    expect(rendersOf(counts.rows, 1)).toBeGreaterThan(rendersOf(rows, 1));
    expect(rendersOf(counts.rows, 2)).toBe(rendersOf(rows, 2));
    expect(wordBtn("θεὸς").className).toContain("bg-mark-link");
    expect(highlighted("syntax-ref")).toEqual(["Gott"]);
  });

  it("scrolls to the verse and flashes the word when a chip in the same chapter is clicked", async () => {
    stubFetch();
    renderAt("/bible/66/1");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: /bezieht sich auf Off 1,1 θεὸς/ }));
    expect(window.HTMLElement.prototype.scrollIntoView).toHaveBeenCalled();
    expect(wordBtn("θεὸς").className).toContain("bg-accent");
    expect(highlighted("syntax-flash")).toEqual(["Gott"]);
    await waitFor(() => expect(wordBtn("θεὸς").className).not.toContain("bg-accent"), {
      timeout: 3000,
    });
    expect(highlights.has("syntax-flash")).toBe(false);
  });

  it("opens the chapter at the verse when a chip points into another chapter", async () => {
    stubFetch();
    const router = renderAt("/bible/66/1");
    await userEvent.click(await screen.findByRole("button", { name: /Subjekt: Off 2,5 Ἰησοῦς/ }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/66/2"));
    expect(router.state.location.hash).toBe("#v5");
    expect(router.state.location.state).toEqual({ syntaxFlash: 9999 });
  });

  it("cycles to Satzbau with G after Grundtext", async () => {
    localStorage.setItem(READER_LEFT_KEY, "original");
    stubFetch();
    renderAt("/bible/66/1");
    await screen.findByRole("group", { name: /Grundtext von Vers 1/ });
    await userEvent.keyboard("g");
    expect(await screen.findByRole("group", { name: /Satzbau von Vers 1/ })).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Satzbau" })).toHaveAttribute("aria-selected", "true");
  });

  it("shows the source line, the legend and the attribution link", async () => {
    stubFetch();
    renderAt("/bible/66/1");
    await screen.findByRole("button", { name: /^ὁ,/ });
    // source and legend lie over the text behind a button, so the head keeps the height of the other tools
    expect(screen.queryByRole("list", { name: "Legende der Hervorhebungen" })).toBeNull();
    const toggle = screen.getByRole("button", { name: "Legende und Quelle" });
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByText("Deutung: MACULA, nicht von uns geprüft")).toBeInTheDocument();
    expect(screen.getByRole("list", { name: "Legende der Hervorhebungen" })).toBeInTheDocument();
    const link = screen.getByRole("link", { name: "MACULA Greek Linguistic Datasets" });
    expect(link).toHaveAttribute("href", "https://github.com/Clear-Bible/macula-greek");
    expect(link.closest("p")).toHaveTextContent(
      "Satzbau: MACULA Greek Linguistic Datasets (CC BY 4.0)",
    );
    // it names the panel it opens, and a click outside closes it
    const panel = document.getElementById(toggle.getAttribute("aria-controls") ?? "");
    expect(panel).toContainElement(
      screen.getByRole("list", { name: "Legende der Hervorhebungen" }),
    );
    await userEvent.click(document.body);
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("list", { name: "Legende der Hervorhebungen" })).toBeNull();
  });

  it("falls back to Grundtext and hides the mode when the chapter has no syntax data", async () => {
    stubFetch({ ...syntax, verses: [] });
    renderAt("/bible/66/1");
    expect(await screen.findByRole("group", { name: /Grundtext von Vers 1/ })).toBeInTheDocument();
    const tabs = within(screen.getByRole("tablist", { name: "Inhalt der Randspalte" }));
    expect(tabs.getByRole("tab", { name: "Grundtext" })).toBeInTheDocument();
    expect(tabs.queryByRole("tab", { name: "Satzbau" })).not.toBeInTheDocument();
    // the choice stays stored for the next chapter
    expect(localStorage.getItem(READER_LEFT_KEY)).toBe("syntax");
  });
});
