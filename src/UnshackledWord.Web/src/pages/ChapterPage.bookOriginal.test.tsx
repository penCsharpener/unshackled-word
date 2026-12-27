import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { memo } from "react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type * as BookPageModule from "@/components/BookPage";
import type * as ButtonModule from "@/components/Button";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { BOOK_TEXT_KEY, resetBookSettings, setBookText } from "@/lib/bible/bookSettings";
import { LXX_FORM_KEY } from "@/lib/bible/lxx";
import { setReaderView } from "@/lib/bible/readerView";
import type { BibleStructureBook } from "@/lib/bible/types";
import { resetSearchState } from "@/lib/search/searchState";
import { ChapterPage } from "./ChapterPage";

const measure = (text: string) => text.replace(/\p{M}/gu, "").length * 0.5;
vi.mock("@/lib/bible/bookMeasure", () => ({
  measureBookText: (text: string) => measure(text),
  measureOriginalText: () => (text: string) => measure(text),
}));
vi.mock("@mdxeditor/editor", () => import("@/test/mdxEditorMock"));

/** Renders of the pages, and of the original words on them by id. */
import { setSpeakerSetting } from "@/lib/bible/speakerSetting";

const renders = vi.hoisted(() => ({ pages: 0, words: new Map<number, number>(), rows: 0 }));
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
    Button: (props: ButtonModule.ButtonProps & { "data-original-id"?: number }) => {
      if ((props as { "data-row-number"?: number })["data-row-number"] !== undefined)
        renders.rows++;
      const id = props["data-original-id"];
      if (id !== undefined) renders.words.set(id, (renders.words.get(id) ?? 0) + 1);
      return actual.Button(props);
    },
  };
});

const VERSES = [1, 2, 3, 4, 5, 6];
const bookOf = (id: number, nameDe: string, abbreviationDe: string): BibleStructureBook => ({
  id,
  testament: id < 40 ? "ot" : "nt",
  nameDe,
  nameEn: nameDe,
  abbreviationDe,
  abbreviationEn: abbreviationDe,
  versesPerChapter: [VERSES.length],
});
const books = [
  bookOf(27, "Daniel", "Dan"),
  bookOf(39, "Maleachi", "Mal"),
  bookOf(40, "Matthäus", "Mt"),
];
const germanOf = (book: number, verse: number) => [1, 2, 3].map((p) => `d${book}v${verse}w${p}`);
/** Ids of the original words; those of the LXX are the same numbers, but other words. */
const idOf = (verse: number, word: number) => verse * 100 + word;
const originalOf = (book: number, text: string, form: string | null) => {
  const sign = text === "lxx" ? `λ${book === 27 ? form : ""}` : "ω";
  return {
    bibleBookId: book,
    text,
    language: text === "lxx" || book >= 40 ? "greek" : "hebrew",
    verses: VERSES.map((verse) => {
      // the LXX has no verse 3 and an addition after verse 4
      const words = text === "lxx" && verse === 3 ? [] : [1, 2].map((w) => `${sign}${verse}.${w}`);
      return {
        hebRefId: book * 1_000_000 + 1000 + verse,
        ids: words.map((_, i) => idOf(verse, i + 1)),
        words,
        ...(book >= 40 && verse === 2 && { partial: [1] }),
        ...(text === "original" && { links: [[2, 0]] }),
        ...(text === "lxx" &&
          verse === 4 && { additions: [{ label: "Dan.1:4.1", ids: [990], words: ["ζζ"] }] }),
      };
    }),
  };
};

const speakersOf = (book: number) => {
  const range = (verse: number, from: number, to: number, speakerId: number) => ({
    verse,
    from,
    to,
    speakerId,
    origin: "source",
  });
  return {
    bibleBookId: book,
    chapter: 1,
    speakers: [
      { id: 1, key: "jesus", nameDe: "Jesus", nameEn: "Jesus" },
      { id: 2, key: "satan", nameDe: "Satan", nameEn: "Satan", colorRank: 1 },
    ],
    german: [range(1, 1, 3, 1), range(2, 1, 1, 1), range(2, 2, 3, 2), range(4, 1, 3, 1)],
    original: [range(1, 1, 2, 1), range(2, 1, 1, 1), range(2, 2, 2, 2)],
    originalShared: [],
  };
};
/** The LXX words have the ids of the original ones on purpose; `λ2.2` renders the first Hebrew word of verse 2. */
const lxxChapter = (book: number) => ({
  bibleBookId: book,
  chapter: 1,
  verses: VERSES.map((verse) => ({
    hebRefId: book * 1_000_000 + 1000 + verse,
    verse,
    units: [
      {
        lxxVerseId: verse,
        bibleBookId: book,
        chapter: 1,
        verse,
        subverse: 0,
        ref: `Mal.1:${verse}`,
        textForm: "",
        mapKind: "",
        isAddition: false,
        differsFromHebrew: false,
        words: [1, 2].map((w) => ({
          id: idOf(verse, w),
          position: w,
          greek: `λ${verse}.${w}`,
          ...(verse === 2 && w === 2 && { hebrewWordIds: [idOf(2, 1)] }),
        })),
      },
    ],
  })),
});

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const asked: string[] = [];
const puts: { verses: number[]; read: boolean }[] = [];
let signedIn = false;
/** Off by default: the word detail loads the speakers even while the colours are off, which renders words once more. */
let withSpeakers = false;

async function answer(input: RequestInfo | URL, init?: RequestInit) {
  const url = new URL(String(input), "http://localhost");
  const path = url.pathname.replace(/^\/api/, "");
  asked.push(path + url.search);
  const number = (pattern: RegExp) => Number(path.match(pattern)?.[1]);
  if (path === "/meta-bible/structure") return json({ books });
  if (path.startsWith("/auth/me")) {
    return signedIn
      ? json({ userId: 1, email: "a@b.c", displayName: "Ada", roles: [] })
      : new Response("", { status: 401 });
  }
  if (path === "/revision/levels") return json([]);
  if (withSpeakers && path.startsWith("/speakers/chapter/"))
    return json(speakersOf(number(/chapter\/(\d+)/)));
  if (path.startsWith("/lxx/chapter/")) return json(lxxChapter(number(/chapter\/(\d+)/)));
  if (path.startsWith("/elberfelder/bookText/")) {
    const book = number(/(\d+)$/);
    return json({
      bibleBookId: book,
      verses: VERSES.map((verse) => ({
        hebRefId: book * 1_000_000 + 1000 + verse,
        chapter: 1,
        verse,
        words: germanOf(book, verse),
      })),
    });
  }
  if (path.startsWith("/originalText/")) {
    const { searchParams } = url;
    return json(
      originalOf(number(/(\d+)$/), searchParams.get("text") ?? "", searchParams.get("form")),
    );
  }
  if (path.startsWith("/elberfelder/chapterWords/")) {
    const book = number(/bookId\/(\d+)/);
    return json({
      bibleBookId: book,
      chapter: 1,
      words: VERSES.flatMap((verse) =>
        germanOf(book, verse).map((wordInContext, i) => ({
          id: verse * 10 + i + 1,
          verse,
          positionInVerse: i + 1,
          wordInContext,
        })),
      ),
    });
  }
  if (path.startsWith("/elberfelder/chapterOriginals/")) {
    const book = number(/bookId\/(\d+)/);
    return json({
      bibleBookId: book,
      chapter: 1,
      language: book < 40 ? "hebrew" : "greek",
      // the second German word is mapped to the first original one; the second has none
      verses: VERSES.map((verse) => ({
        verse,
        words: [1, 2].map((w) => ({
          id: idOf(verse, w),
          position: w,
          original: `ω${verse}.${w}`,
          strongs: "H1",
        })),
        links: [{ germanId: verse * 10 + 2, originalId: idOf(verse, 1) }],
      })),
      lexicon: { H1: { gloss: "Vater-Eintrag" } },
    });
  }
  if (path.startsWith("/lxx/word/")) {
    return json({
      id: number(/(\d+)$/),
      lxxVerseId: 1,
      position: 1,
      greek: "λ",
      ref: "Mal.1:2",
      bibleBookId: 39,
      chapter: 1,
      verse: 2,
      subverse: 0,
    });
  }
  if (path.startsWith("/notes/chapter/")) return json({ notes: [] });
  if (path.startsWith("/reading/chapter/")) {
    if (init?.method !== "PUT") return json({ passId: 7, passName: "1", verses: [] });
    const body = JSON.parse(String(init.body));
    puts.push(body);
    return json({ passId: 7, changed: body.verses });
  }
  if (path.startsWith("/elberfelder/search/verses/chapter/")) return json({ verses: [], total: 0 });
  if (path === "/elberfelder/search/verses/neighbours") return json({});
  return new Response("{}", { status: 404 });
}

beforeEach(async () => {
  localStorage.clear();
  resetSearchState();
  await i18n.changeLanguage("de");
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  asked.length = 0;
  puts.length = 0;
  signedIn = false;
  withSpeakers = false;
  Object.defineProperty(document, "fonts", {
    configurable: true,
    value: { load: async () => [{}], add: () => {} },
  });
  setReaderView("book");
  vi.stubGlobal("fetch", vi.fn(answer));
});

afterEach(() => {
  setReaderView("flow");
  setBookText("de");
  resetBookSettings();
  localStorage.clear();
  resetSearchState();
  vi.unstubAllGlobals();
});

async function renderPage(text: "original" | "lxx", entry = "/bible/39/1") {
  localStorage.setItem(BOOK_TEXT_KEY, JSON.stringify(text));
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
  await waitFor(() => expect(word(1, 1)).toBeInTheDocument());
  return router;
}

const onPage = (selector: string) =>
  [...document.querySelectorAll<HTMLElement>(`.book-page ${selector}`)].find(
    (element) => !element.closest("[inert]"),
  ) as HTMLElement;
const word = (verse: number, at: number) => onPage(`[data-original-id="${idOf(verse, at)}"]`);
const active = () => onPage(".book-number[aria-current]")?.textContent;
const texts = () =>
  within(screen.getByRole("group", { name: "Text der Seite" }))
    .getAllByRole("button")
    .map((b) => b.textContent + (b.getAttribute("aria-pressed") === "true" ? "*" : ""));
const card = () => document.querySelector<HTMLElement>(".book-original-card");
/** The links of the chapter are known. */
const linked = () => waitFor(() => expect(word(2, 1)).toHaveAttribute("data-word-key"));

/** The switch of the page bar; the dock names its tool "Deutsch" too while the original text is on the pages. */
const germanSwitch = () =>
  within(document.querySelector<HTMLElement>(".book-bar-text") as HTMLElement).getByRole("button", {
    name: "Deutsch",
  });

describe("words of the original text in the book view", () => {
  it("opens the detail of the German word of a linked one and marks the clicked word", async () => {
    const user = userEvent.setup();
    await renderPage("original");
    await linked();
    await user.click(word(2, 1));
    await waitFor(() => expect(word(2, 1)).toHaveAttribute("aria-expanded", "true"));
    expect(word(2, 1).className).toContain("bg-mark-same");
    expect(screen.getAllByRole("dialog")[0]).toHaveTextContent("d39v2w2");
    expect(card()).toBeNull();
    await waitFor(() => expect(active()).toBe("2"));
    expect(word(2, 1)).toBeInTheDocument();
  });

  it("opens every word in its own verse, also where the LXX is chosen for the New Testament", async () => {
    const user = userEvent.setup();
    await renderPage("lxx", "/bible/40/1");
    expect(word(1, 1)).toHaveTextContent("ω1.1");
    await linked();
    for (const verse of [5, 2, 6, 1]) {
      await user.click(word(verse, 1));
      await waitFor(() => expect(word(verse, 1)).toHaveAttribute("aria-expanded", "true"));
      const detail = screen.getAllByRole("dialog")[0];
      expect(detail).toHaveTextContent(`Matthäus 1,${verse}`);
      expect(detail).toHaveTextContent(`d40v${verse}w2`);
      await waitFor(() => expect(active()).toBe(String(verse)));
    }
    await user.click(word(3, 2));
    await waitFor(() => expect(card()).toHaveTextContent("Vater-Eintrag"));
  });

  it("keeps the focus in the book when the key T replaces the focused word", async () => {
    const user = userEvent.setup();
    await renderPage("original");
    word(2, 2).focus();
    await user.keyboard("t");
    await waitFor(() => expect(word(2, 2)).toHaveTextContent("λ"));
    expect(document.querySelector(".book-area")).toHaveFocus();
    // typed text is no key
    const field = document.body.appendChild(document.createElement("input"));
    field.focus();
    await user.keyboard("t");
    expect(field).toHaveValue("t");
    expect(localStorage.getItem(BOOK_TEXT_KEY)).toBe('"lxx"');
    field.remove();
  });

  it("opens the own entry of a word without a German one, by keyboard too", async () => {
    const user = userEvent.setup();
    await renderPage("original");
    await linked();
    expect(word(3, 2)).not.toHaveAttribute("data-word-key");
    word(3, 2).focus();
    await user.keyboard("{Enter}");
    await waitFor(() => expect(card()).toHaveTextContent("Vater-Eintrag"));
    expect(card()).toHaveFocus();
    expect(word(3, 2)).toHaveAttribute("aria-controls", card()?.id);
    await waitFor(() => expect(active()).toBe("3"));
    await user.keyboard("{Escape}");
    expect(card()).toBeNull();
    expect(word(3, 2)).toHaveFocus();
    // a second click closes it, a linked word replaces it
    await user.click(word(3, 2));
    await waitFor(() => expect(card()).not.toBeNull());
    await user.click(word(3, 2));
    expect(card()).toBeNull();
    await user.click(word(3, 2));
    await user.click(word(2, 1));
    await waitFor(() => expect(word(2, 1)).toHaveAttribute("aria-expanded", "true"));
    expect(card()).toBeNull();
  });

  it("renders only the words concerned when one is opened or hovered, and no page", async () => {
    const user = userEvent.setup();
    await renderPage("original", "/bible/39/1#v2");
    await linked();
    await waitFor(() => expect(active()).toBe("2"));
    renders.pages = 0;
    renders.words.clear();
    await user.click(word(2, 1));
    await waitFor(() => expect(word(2, 1)).toHaveAttribute("aria-expanded", "true"));
    expect([...renders.words.keys()]).toEqual([idOf(2, 1)]);
    renders.words.clear();
    await user.click(word(2, 2));
    await waitFor(() => expect(card()).not.toBeNull());
    expect([...renders.words.keys()].sort()).toEqual([idOf(2, 1), idOf(2, 2)]);
    renders.words.clear();
    await user.hover(word(5, 1));
    expect([...renders.words.keys()].every((id) => [idOf(5, 1), idOf(2, 2)].includes(id))).toBe(
      true,
    );
    expect(renders.pages).toBe(0);
  });

  it("moves the zoomed page by dragging, which opens no word", async () => {
    // the document itself is German, too
    document.documentElement.lang = "de";
    await renderPage("original");
    await linked();
    const area = document.querySelector(".book-area") as HTMLElement;
    const drag = (element: HTMLElement) => {
      const mouse = { pointerId: 1, pointerType: "mouse", button: 0 };
      fireEvent.pointerDown(element, { ...mouse, clientX: 100, clientY: 100 });
      fireEvent.pointerMove(window, { ...mouse, clientX: 60, clientY: 70 });
      fireEvent.pointerUp(window, { ...mouse, clientX: 60, clientY: 70 });
      fireEvent.click(element, { detail: 1 });
    };
    fireEvent.keyDown(window, { key: "+" });
    const { scrollLeft, scrollTop } = area;
    drag(word(3, 2));
    expect([area.scrollLeft - scrollLeft, area.scrollTop - scrollTop]).toEqual([40, 30]);
    expect(card()).toBeNull();
    fireEvent.click(word(3, 2), { detail: 1 });
    await waitFor(() => expect(card()).not.toBeNull());
  });

  it("marks words that are not in all main editions", async () => {
    await renderPage("original", "/bible/40/1");
    expect(word(2, 2)).toHaveAttribute("title", "Nicht in allen Hauptausgaben");
    expect(word(2, 2).className).toContain("decoration-dotted");
    expect(word(2, 1)).not.toHaveAttribute("title");
  });

  it("ticks a verse by its number, also in the German text", async () => {
    const user = userEvent.setup();
    signedIn = true;
    await renderPage("original");
    const number = () => onPage('[data-verse="1:4"]');
    await waitFor(() => expect(number()).toHaveAttribute("aria-pressed", "false"));
    await user.click(number());
    await waitFor(() => expect(puts).toHaveLength(1));
    expect(puts[0]).toMatchObject({ verses: [4], read: true });
    expect(number()).toHaveAttribute("aria-pressed", "true");
    await user.click(germanSwitch());
    await waitFor(() => expect(word(1, 1)).toBeUndefined());
    expect(number()).toHaveAttribute("aria-pressed", "true");
  });

  it("says that search marks are only visible in German", async () => {
    localStorage.setItem("uw.search.query", "Vater");
    localStorage.setItem("uw.search.tab", "verses");
    localStorage.setItem("uw.search.mark", "true");
    resetSearchState();
    await renderPage("original");
    const bar = await screen.findByTestId("search-mark-bar");
    expect(bar).toHaveTextContent("nur im deutschen Text sichtbar");
    fireEvent.click(germanSwitch());
    await waitFor(() => expect(bar).not.toHaveTextContent("nur im deutschen Text sichtbar"));
  });
});

describe("the LXX in the book view", () => {
  it("opens the entry of the LXX word, shows dashes and muted additions with their label", async () => {
    const user = userEvent.setup();
    await renderPage("lxx");
    expect(texts()).toEqual(["Deutsch", "Grundtext", "LXX*"]);
    expect(screen.getByTitle("In der LXX nicht vorhanden")).toHaveTextContent("–");
    const [label, added] = document.querySelectorAll(".book-page [data-addition]");
    expect(label).toHaveTextContent("Mal 1,4.1");
    expect(added).toHaveTextContent("ζζ");
    expect(added).toHaveClass("text-fg-muted");

    await user.click(word(2, 1));
    await waitFor(() => expect(card()).toHaveTextContent("Mal 1,2"));
    expect(asked).toContain(`/lxx/word/${idOf(2, 1)}`);
    expect(word(2, 1).className).toContain("bg-mark-same");
    // its number is also that of a Hebrew word with a German one: that one is not opened
    expect(word(2, 1)).not.toHaveAttribute("data-word-key");
    await waitFor(() => expect(active()).toBe("2"));
    await user.click(within(card() as HTMLElement).getByRole("button", { name: "Schließen" }));
    expect(card()).toBeNull();
  });

  it("falls back to the original in the New Testament and comes back in the Old", async () => {
    const router = await renderPage("lxx");
    fireEvent.keyDown(window, { key: "ArrowRight" });
    await waitFor(() => expect(router.state.location.pathname).toBe("/bible/40/1"));
    await waitFor(() => expect(word(1, 1)).toHaveTextContent("ω1.1"));
    expect(texts()).toEqual(["Deutsch", "Grundtext*"]);
    expect(localStorage.getItem(BOOK_TEXT_KEY)).toBe('"lxx"');
    expect(asked.some((path) => path.startsWith("/originalText/40?text=lxx"))).toBe(false);
    fireEvent.keyDown(window, { key: "ArrowLeft" });
    await waitFor(() => expect(word(1, 1)).toHaveTextContent("λ1.1"));
    expect(texts()).toEqual(["Deutsch", "Grundtext", "LXX*"]);
  });

  it("follows the text form of Daniel that is chosen in the panel", async () => {
    const user = userEvent.setup();
    vi.stubGlobal("matchMedia", (query: string) => ({
      matches: query.includes("min-width"),
      addEventListener: () => {},
      removeEventListener: () => {},
    }));
    await renderPage("lxx", "/bible/27/1");
    expect(word(1, 1)).toHaveTextContent("λth1.1");
    await user.click(screen.getByRole("tab", { name: "LXX" }));
    const old = await screen.findByRole("button", { name: "Old Greek" });
    await user.click(old);
    await waitFor(() => expect(word(1, 1)).toHaveTextContent("λog1.1"));
    expect(localStorage.getItem(LXX_FORM_KEY)).toBe("og");
    await user.click(screen.getByRole("button", { name: "Theodotion" }));
    await waitFor(() => expect(word(1, 1)).toHaveTextContent("λth1.1"));
  });
});

describe("Book view: German beside the original text, speaker colours on it", () => {
  const wide = () =>
    vi.stubGlobal("matchMedia", (query: string) => ({
      matches: query.includes("min-width"),
      addEventListener: () => {},
      removeEventListener: () => {},
    }));
  const left = () => screen.getByRole("complementary", { name: "Randspalte" });
  const paneWord = (text: string) =>
    within(left()).getByRole("button", { name: new RegExp(`„${text}“`) });
  const speakerOf = (verse: number, at: number) => word(verse, at)?.getAttribute("data-speaker");
  beforeEach(() => {
    withSpeakers = true;
  });

  afterEach(() => act(() => setSpeakerSetting("off")));

  it.each(["original", "lxx"] as const)(
    "shows the German verses in the left pane while the pages hold %s, and the original again for German",
    async (text) => {
      wide();
      const user = userEvent.setup();
      await renderPage(text);
      expect(within(left()).getByRole("tab", { name: "Deutsch" })).toHaveAttribute(
        "aria-selected",
        "true",
      );
      await waitFor(() => expect(paneWord("d39v1w2")).toBeInTheDocument());
      expect(within(left()).getByLabelText("Deutscher Text von Vers 1")).toHaveTextContent(
        "d39v1w1 d39v1w2 d39v1w3",
      );
      expect(within(left()).queryByRole("combobox")).not.toBeInTheDocument();
      // what is still loading renders the rows
      await act(() => new Promise((done) => setTimeout(done, 100)));
      renders.rows = 0;
      await user.hover(paneWord("d39v1w2"));
      expect(renders.rows).toBe(0);
      await user.click(paneWord("d39v1w2"));
      expect(paneWord("d39v1w2")).toHaveAttribute("aria-expanded", "true");
      await user.keyboard("{Escape}");
      await waitFor(() => expect(paneWord("d39v1w2")).toHaveFocus());
      await user.click(germanSwitch());
      await waitFor(() =>
        expect(within(left()).getByRole("tab", { name: "Grundtext" })).toBeInTheDocument(),
      );
      expect(within(left()).queryByRole("tab", { name: "Deutsch" })).not.toBeInTheDocument();
    },
  );

  it("colours the Hebrew words on the pages by their speaker, without a panel", async () => {
    act(() => setSpeakerSetting("all"));
    await renderPage("original");
    await waitFor(() => expect(speakerOf(1, 1)).toBe("jesus"));
    expect(speakerOf(2, 1)).toBe("jesus");
    expect(speakerOf(2, 2)).toBe("2");
    expect(speakerOf(3, 1)).toBeNull();
    expect(screen.queryAllByRole("complementary")).toHaveLength(0);
    act(() => setSpeakerSetting("off"));
    expect(document.querySelector("[data-speakers]")).toBeNull();
  });

  it("colours an LXX word only by its linked words or a verse with one speaker, never an addition", async () => {
    act(() => setSpeakerSetting("all"));
    await renderPage("lxx");
    await waitFor(() => expect(speakerOf(2, 2)).toBe("jesus"));
    expect(speakerOf(1, 1)).toBe("jesus");
    // two speakers and no link, although the Hebrew word of the same id has one
    expect(speakerOf(2, 1)).toBeNull();
    expect(speakerOf(4, 1)).toBe("jesus");
    expect(onPage('[data-original-id="990"]').getAttribute("data-speaker")).toBeNull();
  });
});
