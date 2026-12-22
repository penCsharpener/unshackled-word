import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { OLD_SIDE_PANEL_KEY, READER_INLINE_KEY } from "@/lib/bible/readerSettings";
import type {
  BibleStructureBook,
  GetChapterOriginalsResponse,
  SimilarVerseHit,
  VerseSimilarVerses,
} from "@/lib/bible/types";
import { fixtureBooks, fixtureChapterWords } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";
import type * as VerseRowModule from "./chapter/VerseRow";

/** Renders of the verse rows (`v1`). */
const renders = vi.hoisted(() => new Map<string, number>());
vi.mock("./chapter/VerseRow", async (original) => {
  const actual = await original<typeof VerseRowModule>();
  return {
    VerseRow: (props: VerseRowModule.VerseRowProps) => {
      renders.set(`v${props.verse}`, (renders.get(`v${props.verse}`) ?? 0) + 1);
      return actual.VerseRow(props);
    },
  };
});

const john: BibleStructureBook = {
  id: 43,
  testament: "nt",
  nameDe: "Johannes",
  nameEn: "John",
  abbreviationDe: "Joh",
  abbreviationEn: "John",
  versesPerChapter: Array<number>(21).fill(20),
};
const originals: GetChapterOriginalsResponse = {
  bibleBookId: 43,
  chapter: 3,
  language: "greek",
  verses: [{ verse: 1, words: [{ id: 901, position: 1, original: "ΑΛΦΑ" }], links: [] }],
};
/** Seven invented references of verse 1, two of verse 2. */
const many = [1, 2, 3, 4, 5, 6, 7].map((chapter) => ({
  bibleBookId: 19,
  chapter,
  verse: 1,
}));
const few = [
  { bibleBookId: 19, chapter: 33, verse: 6 },
  { bibleBookId: 1, chapter: 1, verse: 3 },
];

let requests: string[];

function stubServer() {
  requests = [];
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      requests.push(url);
      const json = (body: unknown) => new Response(JSON.stringify(body));
      if (url.includes("/meta-bible/structure")) return json({ books: [...fixtureBooks, john] });
      if (url.includes("/auth/me")) return new Response("", { status: 401 });
      if (url.includes("chapterOriginals")) return json(originals);
      if (url.includes("chapterWords")) return json(fixtureChapterWords);
      if (url.includes("chapterCrossReferences")) {
        return json({
          bibleBookId: 43,
          chapter: 3,
          verses: [
            { verse: 1, references: many },
            { verse: 2, references: few },
          ],
        });
      }
      if (url.includes("similarVerses/")) {
        return json({ bibleBookId: 43, chapter: 3, verses: similarVerses });
      }
      if (url.includes("crossReferenceTexts")) {
        return json({
          references: many.map((r) => ({
            ...r,
            verses: [{ verse: 1, text: `Erfundener Text ${r.chapter}` }],
          })),
        });
      }
      return new Response("{}", { status: 404 });
    }),
  );
}

const similarHit: SimilarVerseHit = {
  hebRefId: 1001001,
  bibleBookId: 1,
  chapter: 1,
  verse: 1,
  text: "Erfundener ähnlicher Vers",
  score: 1,
  rank: 1,
  sharedCount: 1,
  phraseCount: 0,
  shared: [],
  phrases: [],
  targetPositions: [],
  sourcePositions: [],
};
let similarVerses: VerseSimilarVerses[] = [];

async function openChapter(rem: number, path = "/bible/43/3") {
  vi.stubGlobal("matchMedia", (query: string) => ({
    matches: rem >= Number(/([\d.]+)rem/.exec(query)?.[1] ?? Number.POSITIVE_INFINITY),
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: [path] },
  );
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  await screen.findByText("Dieser");
  return router;
}

const dock = () => within(screen.getByRole("navigation", { name: "Studienwerkzeuge" }));
const sheet = () => screen.findByRole("dialog", { name: "Werkzeuge" });
const row = (verse: number) => document.getElementById(`v${verse}`) as HTMLElement;
/** The tools under a verse in the order they stand in the row. */
const modes = (verse: number) =>
  [...row(verse).querySelectorAll<HTMLElement>("[data-mode]")].map((e) => e.dataset.mode);
const texts = () => requests.filter((url) => url.includes("crossReferenceTexts"));
const fetched = (part: string) => requests.some((url) => url.includes(part));

beforeEach(async () => {
  renders.clear();
  similarVerses = [];
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  window.scrollBy = vi.fn();
  await i18n.changeLanguage("de");
  stubServer();
});
afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
  localStorage.clear();
});

describe("ChapterPage tools under each verse", () => {
  it("starts every tab of the sheet except Wort with the switch and stores the choice", async () => {
    await openChapter(24);
    expect(fetched("chapterCrossReferences")).toBe(false);
    await userEvent.click(dock().getByRole("button", { name: "Verweise" }));
    const dialog = await sheet();
    const sw = await within(dialog).findByRole("switch", { name: "Unter jedem Vers zeigen" });
    expect(sw).toHaveAttribute("aria-checked", "false");
    expect(modes(1)).toEqual([]);
    await userEvent.click(sw);
    expect(localStorage.getItem(READER_INLINE_KEY)).toBe("tsk");
    expect(sw).toHaveAttribute("aria-checked", "true");
    expect(within(row(1)).getByRole("group", { name: "Querverweise zu Vers 1" })).toBeVisible();
    expect(modes(2)).toEqual(["tsk"]);
    for (const name of ["Grundtext", "Satzbau", "Ähnlich"]) {
      await userEvent.click(within(dialog).getByRole("tab", { name }));
      expect(
        await within(dialog).findByRole("switch", { name: "Unter jedem Vers zeigen" }),
      ).toHaveAttribute("aria-checked", "false");
    }
    await userEvent.click(within(dialog).getByRole("tab", { name: "Wort" }));
    expect(within(dialog).queryByRole("switch", { name: "Unter jedem Vers zeigen" })).toBeNull();
  });

  it("marks a tool that is on with a dot on the dock icon and says so in its name", async () => {
    localStorage.setItem(READER_INLINE_KEY, "original tsk");
    await openChapter(24);
    expect(
      dock().getByRole("button", { name: "Verweise, wird unter jedem Vers gezeigt" }),
    ).toBeInTheDocument();
    expect(
      dock().getByRole("button", { name: "Grundtext, wird unter jedem Vers gezeigt" }),
    ).toBeInTheDocument();
    expect(dock().getByRole("button", { name: "Ähnlich" })).toBeInTheDocument();
    expect(dock().getAllByTestId("dock-dot")).toHaveLength(2);
  });

  it("shows several tools at once in the fixed order, whatever the order they were switched on in", async () => {
    localStorage.setItem(READER_INLINE_KEY, "similar tsk original");
    await openChapter(24);
    await waitFor(() => expect(modes(1)).toEqual(["original", "tsk"]));
    expect(localStorage.getItem(READER_INLINE_KEY)).toBe("similar tsk original");
    await userEvent.click(
      dock().getByRole("button", { name: "Ähnlich, wird unter jedem Vers gezeigt" }),
    );
    const dialog = await sheet();
    await userEvent.click(within(dialog).getByRole("switch", { name: "Unter jedem Vers zeigen" }));
    expect(localStorage.getItem(READER_INLINE_KEY)).toBe("original tsk");
  });

  it("keeps the choice over a reload and into the next chapter", async () => {
    const router = await openChapter(24);
    await userEvent.click(dock().getByRole("button", { name: "Verweise" }));
    await userEvent.click(
      await within(await sheet()).findByRole("switch", { name: "Unter jedem Vers zeigen" }),
    );
    expect(modes(1)).toEqual(["tsk"]);
    cleanup();
    await openChapter(24);
    await waitFor(() => expect(modes(1)).toEqual(["tsk"]));
    await act(() => router.navigate("/bible/43/4"));
    await waitFor(() => expect(modes(1)).toEqual(["tsk"]));
    expect(modes(2)).toEqual(["tsk"]);
  });

  it("takes the single mode of uw.sidePanel over once", async () => {
    localStorage.setItem(OLD_SIDE_PANEL_KEY, "similar");
    await openChapter(24);
    expect(
      dock().getByRole("button", { name: "Ähnlich, wird unter jedem Vers gezeigt" }),
    ).toBeInTheDocument();
    expect(localStorage.getItem(READER_INLINE_KEY)).toBeNull();
    await userEvent.click(
      dock().getByRole("button", { name: "Ähnlich, wird unter jedem Vers gezeigt" }),
    );
    await userEvent.click(
      await within(await sheet()).findByRole("switch", { name: "Unter jedem Vers zeigen" }),
    );
    expect(localStorage.getItem(READER_INLINE_KEY)).toBe("");
    expect(localStorage.getItem(OLD_SIDE_PANEL_KEY)).toBe("similar");
  });

  it("fetches the data of the tools that are on, and nothing else", async () => {
    localStorage.setItem(READER_INLINE_KEY, "tsk");
    await openChapter(24);
    await waitFor(() => expect(fetched("chapterCrossReferences")).toBe(true));
    expect(fetched("chapterOriginals")).toBe(false);
    expect(fetched("similarVerses/")).toBe(false);
    expect(texts()).toHaveLength(0);
  });

  it("shows five references and the count; the count opens the sheet with all of them", async () => {
    localStorage.setItem(READER_INLINE_KEY, "tsk");
    await openChapter(24);
    const group = await within(row(1)).findByRole("group", { name: "Querverweise zu Vers 1" });
    const buttons = within(group).getAllByRole("button");
    expect(buttons.map((b) => b.textContent)).toEqual([
      "Ps 1,1",
      "Ps 2,1",
      "Ps 3,1",
      "Ps 4,1",
      "Ps 5,1",
      "+2",
    ]);
    expect(texts()).toHaveLength(0);
    expect(screen.queryByRole("dialog", { name: "Werkzeuge" })).toBeNull();
    await userEvent.click(
      within(group).getByRole("button", { name: "2 weitere Querverweise zu Vers 1 anzeigen" }),
    );
    const dialog = await sheet();
    expect(within(dialog).getByRole("tab", { name: "Verweise" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(await within(dialog).findByText("7 Querverweise")).toBeInTheDocument();
    for (const chapter of [1, 2, 3, 4, 5, 6, 7]) {
      expect(await within(dialog).findByText(`Erfundener Text ${chapter}`)).toBeInTheDocument();
    }
    // the texts are those of the opened verse only
    expect(texts()).toHaveLength(1);
    expect(texts()[0]).toContain("/verseId/1");
  });

  it("between 64 and 80rem shows all references under the verse, the text on hover", async () => {
    localStorage.setItem(READER_INLINE_KEY, "tsk");
    await openChapter(70);
    const group = await within(row(1)).findByRole("group", { name: "Querverweise zu Vers 1" });
    const links = within(group).getAllByRole("link");
    expect(links).toHaveLength(many.length);
    expect(texts()).toHaveLength(0);
    await userEvent.hover(links[0] as HTMLElement);
    expect(await screen.findByTestId("cross-reference-preview")).toBeInTheDocument();
    expect(texts()).toHaveLength(1);
  });

  it("between 64 and 80rem a tap opens the similar verses under the verse, in place", async () => {
    localStorage.setItem(READER_INLINE_KEY, "similar");
    similarVerses = [
      { hebRefId: 43003001, bibleBookId: 43, chapter: 3, verse: 1, hits: [similarHit] },
    ];
    await openChapter(70);
    const group = await within(row(1)).findByRole("group", { name: "Ähnliche Verse zu V. 1" });
    await userEvent.click(within(group).getAllByRole("button")[0] as HTMLElement);
    expect(await within(row(1)).findByTestId("similar-hits")).toBeInTheDocument();
    expect(screen.queryByRole("dialog", { name: "Werkzeuge" })).toBeNull();
    // another verse becomes the active one: the hits under verse 1 close
    await userEvent.click(screen.getByRole("button", { name: "Vers 2 wählen" }));
    await waitFor(() => expect(within(row(1)).queryByTestId("similar-hits")).toBeNull());
    // choosing verse 1 again does not bring them back: they open only by a tap
    await userEvent.click(screen.getByRole("button", { name: "Vers 1 wählen" }));
    expect(within(row(1)).queryByTestId("similar-hits")).toBeNull();
  });

  it("keeps the verse at its height when a tool is switched on", async () => {
    await openChapter(24, "/bible/43/3#v2");
    // jsdom has no layout: the switch moves verse 2 down by 30 px
    vi.spyOn(Element.prototype, "getBoundingClientRect").mockImplementation(function (
      this: Element,
    ) {
      const top = this.id === "v2" ? 200 + (localStorage.getItem(READER_INLINE_KEY) ? 30 : 0) : 0;
      return {
        top,
        bottom: top + 60,
        left: 0,
        right: 0,
        width: 0,
        height: 60,
        x: 0,
        y: top,
        toJSON: () => ({}),
      };
    });
    await userEvent.click(dock().getByRole("button", { name: "Verweise" }));
    const sw = await within(await sheet()).findByRole("switch", {
      name: "Unter jedem Vers zeigen",
    });
    await userEvent.click(sw);
    await waitFor(() => expect(window.scrollBy).toHaveBeenCalledWith(0, 30));
    vi.restoreAllMocks();
  });

  it("re-renders the verse rows once per switch and not at all while the sheet is used", async () => {
    await openChapter(24);
    await userEvent.click(dock().getByRole("button", { name: "Verweise" }));
    const dialog = await sheet();
    const sw = await within(dialog).findByRole("switch", { name: "Unter jedem Vers zeigen" });
    await within(dialog).findByText("7 Querverweise");
    // a tool that is opened for the first time asks for its chapter data: the page follows once
    await userEvent.click(within(dialog).getByRole("tab", { name: "Ähnlich" }));
    await waitFor(() => expect(fetched("similarVerses/")).toBe(true));
    await within(dialog).findByRole("switch", { name: "Unter jedem Vers zeigen" });
    await userEvent.click(within(dialog).getByRole("tab", { name: "Verweise" }));
    await within(dialog).findByText("7 Querverweise");
    const settled = new Map(renders);
    await userEvent.click(within(dialog).getByRole("tab", { name: "Ähnlich" }));
    await userEvent.click(within(dialog).getByRole("tab", { name: "Verweise" }));
    expect(renders.get("v1")).toBe(settled.get("v1"));
    expect(renders.get("v2")).toBe(settled.get("v2"));
    await userEvent.click(within(dialog).getByRole("switch", { name: "Unter jedem Vers zeigen" }));
    expect(sw).toBeTruthy();
    expect(renders.get("v1")).toBe((settled.get("v1") ?? 0) + 1);
    expect(renders.get("v2")).toBe((settled.get("v2") ?? 0) + 1);
  });
});
