import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type * as ButtonModule from "@/components/Button";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { BibleStructureBook } from "@/lib/bible/types";
import { fixtureBooks, fixtureChapterWords } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";

/** Renders per word (`data-word-key`): `ReaderWord` renders exactly one Button. */
const wordRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/Button", async (original) => {
  const actual = await original<typeof ButtonModule>();
  return {
    ...actual,
    Button: (props: ButtonModule.ButtonProps & { "data-word-key"?: string }) => {
      const key = props["data-word-key"];
      if (key) wordRenders.set(key, (wordRenders.get(key) ?? 0) + 1);
      return actual.Button(props);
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

function stubWidth(rem: number) {
  vi.stubGlobal(
    "matchMedia",
    (query: string) =>
      ({
        matches: rem >= Number(/([\d.]+)rem/.exec(query)?.[1] ?? Number.POSITIVE_INFINITY),
        media: query,
        addEventListener: () => {},
        removeEventListener: () => {},
      }) as unknown as MediaQueryList,
  );
}

async function openChapter(rem: number) {
  stubWidth(rem);
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.includes("/meta-bible/structure")) {
        return new Response(JSON.stringify({ books: [...fixtureBooks, john] }));
      }
      if (url.includes("/auth/me")) return new Response("", { status: 401 });
      if (url.includes("chapterWords")) return new Response(JSON.stringify(fixtureChapterWords));
      return new Response("{}", { status: 404 });
    }),
  );
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: ["/bible/43/3"] },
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

/** `wordKey` of the fixture words is `b<id>`. */
const word = (id: number) =>
  document.querySelector<HTMLElement>(`[data-word-key="b${id}"]`) as HTMLElement;
const detailOf = (name: string) => screen.findByRole("dialog", { name: `Grundtext zu „${name}“` });
const chips = () =>
  within(screen.getByRole("list", { name: "Zuletzt" }))
    .getAllByRole("button")
    .map((b) => b.textContent);
const rect = (top: number, bottom: number) =>
  ({ top, bottom, left: 0, right: 10, width: 10, height: bottom - top }) as DOMRect;

const MENSCH = 4;
const DIESER = 5;
const KAM = 6;
const ZU = 7;
const JESU = 8;

beforeEach(async () => {
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  await i18n.changeLanguage("de");
});
afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe("ChapterPage word detail in the fly-out", () => {
  it("opens beside the text, outside the verses, with the reference as title", async () => {
    await openChapter(90);
    await userEvent.click(word(MENSCH));
    const detail = await detailOf("Mensch");
    expect(within(detail).getByRole("heading", { name: "Johannes 3,1" })).toBeInTheDocument();
    expect(detail.closest("[data-flyout]")).toHaveAttribute("data-flyout", "margin-right");
    expect(detail.closest("article")).toBeNull();
    expect(detail).not.toHaveAttribute("aria-modal");
  });

  it("steps with the arrow keys, also into the next verse, and moves the focus along", async () => {
    const router = await openChapter(90);
    await userEvent.click(word(MENSCH));
    await detailOf("Mensch");
    await userEvent.keyboard("{ArrowRight}");
    const next = await detailOf("Dieser");
    expect(within(next).getByRole("heading", { name: "Johannes 3,2" })).toBeInTheDocument();
    expect(word(DIESER)).toHaveFocus();
    expect(word(DIESER)).toHaveAttribute("aria-expanded", "true");
    await userEvent.keyboard("{ArrowLeft}{ArrowLeft}");
    await detailOf("ein");
    expect(router.state.location.pathname).toBe("/bible/43/3");
  });

  it("steps with the buttons, keeps the focus there and ends at the chapter", async () => {
    await openChapter(90);
    await userEvent.click(word(2));
    await detailOf("war");
    await userEvent.click(screen.getByRole("button", { name: "Voriges Wort" }));
    await detailOf("Es");
    expect(screen.getByRole("button", { name: "Voriges Wort" })).toBeDisabled();
    await userEvent.keyboard("{ArrowLeft}");
    await detailOf("Es");
    const next = screen.getByRole("button", { name: "Nächstes Wort" });
    await userEvent.click(next);
    await detailOf("war");
    expect(next).toHaveFocus();
  });

  it("scrolls just far enough when the next word is off the screen", async () => {
    await openChapter(90);
    const scrollBy = vi.spyOn(window, "scrollBy").mockImplementation(() => {});
    await userEvent.click(word(MENSCH));
    await detailOf("Mensch");
    expect(scrollBy).not.toHaveBeenCalled();
    word(DIESER).getBoundingClientRect = () =>
      rect(window.innerHeight + 10, window.innerHeight + 30);
    await userEvent.keyboard("{ArrowRight}");
    await detailOf("Dieser");
    expect(scrollBy).toHaveBeenCalledExactlyOnceWith(0, 38);
  });

  it("offers the last three words under Zuletzt", async () => {
    await openChapter(90);
    await userEvent.click(word(MENSCH));
    await detailOf("Mensch");
    expect(screen.queryByText("Zuletzt")).toBeNull();
    for (const id of [DIESER, KAM, ZU, JESU]) await userEvent.click(word(id));
    await detailOf("Jesu");
    expect(chips()).toEqual(["zu", "kam", "Dieser"]);
    await userEvent.click(screen.getByRole("button", { name: "kam" }));
    await detailOf("kam");
    // back and forth between two words
    expect(chips()).toEqual(["Jesu", "zu", "Dieser"]);
  });

  it("closes with Escape, with the button and with a click on the same word", async () => {
    await openChapter(90);
    await userEvent.click(word(MENSCH));
    await detailOf("Mensch");
    await userEvent.keyboard("{ArrowRight}{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(word(DIESER)).toHaveFocus();

    await userEvent.click(word(MENSCH));
    await userEvent.click(screen.getByRole("button", { name: "Schließen" }));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(word(MENSCH)).toHaveFocus();

    await userEvent.click(word(MENSCH));
    await detailOf("Mensch");
    await userEvent.click(word(MENSCH));
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("takes the focus only when the word was opened with the keyboard", async () => {
    await openChapter(90);
    await userEvent.click(word(MENSCH));
    expect(await detailOf("Mensch")).not.toHaveFocus();
    await userEvent.keyboard("{Escape}{Enter}");
    expect(await detailOf("Mensch")).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    expect(word(MENSCH)).toHaveFocus();
  });

  it("starts a note on the verse of the word", async () => {
    await openChapter(90);
    await userEvent.click(word(KAM));
    await userEvent.click(screen.getByRole("button", { name: "Notiz zu diesem Vers" }));
    expect(await screen.findByRole("dialog", { name: "Johannes 3,2" })).toBeInTheDocument();
  });

  it("closes in another chapter and forgets the last words", async () => {
    const router = await openChapter(90);
    await userEvent.click(word(MENSCH));
    await userEvent.click(word(KAM));
    await act(() => router.navigate("/bible/43/4"));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("does not open for the click that ends a drag, but for the next one", async () => {
    await openChapter(90);
    const user = userEvent.setup();
    await user.pointer([
      { keys: "[MouseLeft>]", target: word(DIESER) },
      { target: word(KAM) },
      { target: word(DIESER) },
      { keys: "[/MouseLeft]", target: word(DIESER) },
    ]);
    // pressed and released on the same word: the browser sends a plain click
    fireEvent.click(word(DIESER), { detail: 1 });
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByRole("button", { name: "Notiz" })).toBeInTheDocument();
    await new Promise((resolve) => setTimeout(resolve, 450));
    await user.click(word(DIESER));
    expect(await detailOf("Dieser")).toBeInTheDocument();
    expect(document.querySelectorAll("[data-selected]")).toHaveLength(0);
  });

  it("closes the detail when a drag starts", async () => {
    await openChapter(90);
    const user = userEvent.setup();
    await user.click(word(MENSCH));
    await user.pointer([
      { keys: "[MouseLeft>]", target: word(DIESER) },
      { target: word(KAM) },
      { target: word(ZU) },
      { keys: "[/MouseLeft]", target: word(ZU) },
    ]);
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(document.querySelectorAll("[data-selected]")).toHaveLength(3);
  });

  it("shows original, lemma and form in a small card on hover, not for the open word", async () => {
    await openChapter(90);
    const war = word(2);
    await userEvent.hover(war);
    const tip = await screen.findByRole("tooltip");
    expect(tip).toHaveTextContent("ἦν");
    expect(tip).toHaveTextContent("εἰμί · Verb · Imperfekt");
    expect(war).toHaveAttribute("aria-describedby", tip.id);
    await userEvent.click(war);
    await detailOf("war");
    expect(screen.queryByRole("tooltip")).toBeNull();
    expect(war).not.toHaveAttribute("aria-describedby");
  });

  it("re-renders only the words whose marking changes (render count)", async () => {
    await openChapter(90);
    await userEvent.click(word(KAM));
    await within(await detailOf("kam")).findByText(/STEPBible/);
    const before = new Map(wordRenders);
    await userEvent.click(word(JESU));
    await within(await detailOf("Jesu")).findByText(/STEPBible/);
    const changed = [...wordRenders.keys()].filter((k) => wordRenders.get(k) !== before.get(k));
    // "kam" loses the selection, "Jesu" gets it, "Jesus" (same Strong's number) the underline
    expect(changed.sort()).toEqual(["b6", "b8", "b9"]);
  });
});

describe("ChapterPage word detail on small screens", () => {
  it("opens as a peek with word, meaning and form, and expands to the tab Wort", async () => {
    await openChapter(24);
    await userEvent.click(word(2));
    const sheet = await detailOf("war");
    expect(sheet).toHaveAttribute("data-view", "peek");
    expect(await within(sheet).findByText("ἦν")).toBeInTheDocument();
    expect(within(sheet).getByText("Verb")).toBeInTheDocument();
    expect(within(sheet).queryByRole("tab")).toBeNull();
    expect(within(sheet).queryByRole("link")).toBeNull();

    await userEvent.click(within(sheet).getByRole("button", { name: "Mehr anzeigen" }));
    expect(sheet).toHaveAttribute("data-view", "expanded");
    expect(within(sheet).getByRole("tab", { name: "Wort" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(within(sheet).getByRole("link", { name: "Alle Stellen" })).toBeInTheDocument();

    // stays expanded while stepping, without the chips of the fly-out
    await userEvent.click(within(sheet).getByRole("button", { name: "Nächstes Wort" }));
    expect(await detailOf("ein")).toHaveAttribute("data-view", "expanded");
    expect(screen.queryByText("Zuletzt")).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Weniger anzeigen" }));
    expect(await detailOf("ein")).toHaveAttribute("data-view", "peek");
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("scrolls the tapped word above the sheet", async () => {
    await openChapter(24);
    const scrollBy = vi.spyOn(window, "scrollBy").mockImplementation(() => {});
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockImplementation(function (
      this: HTMLElement,
    ) {
      return this.hasAttribute("data-study-sheet") ? 200 : 0;
    });
    const bottom = window.innerHeight - 200;
    word(KAM).getBoundingClientRect = () => rect(bottom + 20, bottom + 50);
    await userEvent.click(word(KAM));
    await detailOf("kam");
    expect(scrollBy).toHaveBeenCalledExactlyOnceWith(0, 58);
  });
});
