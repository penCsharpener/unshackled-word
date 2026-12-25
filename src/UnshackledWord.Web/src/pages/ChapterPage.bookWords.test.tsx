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
const activeNumbers = () =>
  [...document.querySelectorAll("[data-verse][aria-current]")].map((e) =>
    e.getAttribute("data-verse"),
  );

describe("word selection in the book view", () => {
  it("marks the verse of a link and opens the detail of a word", async () => {
    const user = userEvent.setup();
    const router = renderPage("/bible/50/2#v5");
    await word("wort-2-5-1");
    expect(activeNumbers()).toEqual(["2:5"]);
    await user.click(await word("wort-2-6-2"));
    expect(detail()).toHaveTextContent("Philipper 2,6");
    expect(await word("wort-2-6-2")).toHaveAttribute("aria-expanded", "true");
    await waitFor(() => expect(activeNumbers()).toEqual(["2:6"]));
    expect(router.state.historyAction).toBe("REPLACE");
    await user.keyboard("{Escape}");
    expect(detail()).not.toBeInTheDocument();
    expect(await word("wort-2-6-2")).toHaveFocus();
  });

  it("steps through the words with the arrows, over a chapter end too", async () => {
    const user = userEvent.setup();
    const router = renderPage("/bible/50/1");
    await user.click(await word("wort-1-2-5"));
    await user.keyboard("{ArrowRight}");
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/50/2"));
    await waitFor(async () =>
      expect(await word("wort-2-1-1")).toHaveAttribute("aria-expanded", "true"),
    );
    expect(await word("wort-2-1-1")).toHaveFocus();
    await user.keyboard("{ArrowLeft}");
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/50/1"));
    expect(detail()).toHaveTextContent("Philipper 1,2");
  });

  it("treats a word broken over two lines as one word", async () => {
    const long = "Totenauferstehung";
    const original = text.verses.map((v) => v.words);
    // the same word in every place: some lines have to break it
    for (const v of text.verses) v.words = v.words.map(() => long);
    try {
      const user = userEvent.setup();
      renderPage("/bible/50/2");
      const rest = await waitFor(() => {
        const found = [...document.querySelectorAll<HTMLElement>("[data-word-index][aria-hidden]")];
        expect(found.length).toBeGreaterThan(0);
        return found[0] as HTMLElement;
      });
      const parts = document.querySelectorAll<HTMLElement>(
        `[data-word-key="${rest.dataset.wordKey}"]`,
      );
      expect(parts).toHaveLength(2);
      expect(`${parts[0]?.textContent}${parts[1]?.textContent}`.replace("-", "")).toBe(long);
      expect(rest).toHaveAttribute("tabindex", "-1");
      expect(parts[0]).not.toHaveAttribute("aria-hidden");
      await user.click(rest);
      expect(detail()).toBeInTheDocument();
      for (const part of parts) expect(part).toHaveAttribute("aria-expanded", "true");
    } finally {
      text.verses.forEach((v, i) => {
        v.words = original[i] as string[];
      });
    }
  });

  it("makes a verse active by its margin number", async () => {
    const user = userEvent.setup();
    renderPage("/bible/50/2");
    await word("wort-2-1-1");
    const [number] = screen.getAllByRole("button", { name: "Vers 4" });
    await user.click(number as HTMLElement);
    await waitFor(() => expect(activeNumbers()).toEqual(["2:4"]));
  });

  it("re-renders only the words concerned, never the pages (render count)", async () => {
    const user = userEvent.setup();
    renderPage("/bible/50/2");
    await user.click(await word("wort-2-1-1"));
    await within(detail() as HTMLElement).findAllByRole("button");
    const pages = renders.pages;
    const before = new Map(renders.buttons);
    await user.click(await word("wort-2-3-2"));
    await waitFor(() => expect(activeNumbers()).toEqual(["2:3"]));
    expect(renders.pages).toBe(pages);
    const changed = [...renders.buttons.keys()].filter(
      (k) => renders.buttons.get(k) !== before.get(k),
    );
    // the two words, and the two margin numbers that lose and get the mark
    expect(changed.sort()).toEqual(["2:1", "2:3", "b2011", "b2032"]);
  });

  it("opens the dock and steps the verse in the study sheet", async () => {
    const user = userEvent.setup();
    renderPage("/bible/50/2");
    await word("wort-2-1-1");
    await user.click(screen.getByRole("button", { name: "Verweise" }));
    await user.click(screen.getByRole("button", { name: "Nächster Vers" }));
    await waitFor(() => expect(activeNumbers()).toEqual(["2:2"]));
    expect(screen.getByRole("dialog")).toHaveTextContent("Philipper 2,2");
    expect(screen.getByRole("button", { name: "Notiz zum Vers 2" })).toBeInTheDocument();
  });
});
