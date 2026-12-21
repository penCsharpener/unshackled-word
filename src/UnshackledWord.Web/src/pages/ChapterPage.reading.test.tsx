import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { BibleStructureBook } from "@/lib/bible/types";
import { READING_FAB_KEY, READING_TRACKING_KEY } from "@/lib/reading/settings";
import { fixtureBooks, fixtureChapterWords } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";

const john: BibleStructureBook = {
  id: 43,
  testament: "nt",
  nameDe: "Johannes",
  nameEn: "John",
  abbreviationDe: "Joh",
  abbreviationEn: "John",
  versesPerChapter: Array<number>(21).fill(20),
};
/** Rendered `Button`s by accessible name, to count which verse columns render. */
const renders = vi.hoisted(() => ({ labels: [] as string[] }));
vi.mock("@/components/Button", async (original) => {
  const actual = await original<typeof import("@/components/Button")>();
  return {
    ...actual,
    Button: (props: Parameters<typeof actual.Button>[0]) => {
      if (props["aria-label"]) renders.labels.push(props["aria-label"]);
      return actual.Button(props);
    },
  };
});
vi.mock("@mdxeditor/editor", () => import("@/test/mdxEditorMock"));

const [firstWord] = fixtureChapterWords.words;
const words = {
  ...fixtureChapterWords,
  words: [1, 2, 3, 4, 5, 6].map((verse) => ({
    ...firstWord,
    id: verse,
    verse,
    wordInContext: `Wort${verse}`,
  })),
};

interface Server {
  read: Set<number>;
  puts: { verses: number[]; read: boolean; passId?: number; language: string }[];
  fail: boolean;
}

function stubServer(signedIn: boolean, read: number[] = []): Server {
  const server: Server = { read: new Set(read), puts: [], fail: false };
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      const json = (body: unknown) => new Response(JSON.stringify(body));
      if (url.includes("/meta-bible/structure")) return json({ books: [...fixtureBooks, john] });
      if (url.includes("/auth/me"))
        return signedIn
          ? json({ userId: 1, email: "a@b.c", displayName: "Ada" })
          : new Response("", { status: 401 });
      if (url.includes("/revision/levels")) return json([]);
      if (url.includes("/reading/chapter/43/3")) {
        if (init?.method !== "PUT")
          return json({ passId: 7, passName: "Durchgang 1", verses: [...server.read].sort() });
        if (server.fail) return new Response("", { status: 500 });
        const body = JSON.parse(String(init.body)) as Server["puts"][number];
        server.puts.push(body);
        const changed = body.verses.filter((v) => server.read.has(v) !== body.read);
        for (const v of changed) body.read ? server.read.add(v) : server.read.delete(v);
        return json({ passId: 7, changed });
      }
      if (url.includes("/chapterWords/")) return json(words);
      if (url.includes("/notes/")) return json({ notes: [] });
      return json({ verses: [] });
    }),
  );
  return server;
}

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: ["/bible/43/3"] },
  );
  const view = render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <AuthProvider>
          <RouterProvider router={router} />
        </AuthProvider>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { ...view, path: () => router.state.location.pathname };
}

const number = (verse: number) => screen.getByRole("button", { name: `Vers ${verse} gelesen` });
const ready = () => screen.findByRole("button", { name: "Vers 1 gelesen" });
const pressed = () =>
  [1, 2, 3, 4, 5, 6].filter((v) => number(v).getAttribute("aria-pressed") === "true");

function drag(from: number, to: number) {
  fireEvent.pointerDown(number(from), { button: 0, pointerId: 1 });
  document.elementFromPoint = () => document.querySelector(`#v${to}`);
  fireEvent.pointerMove(number(from), { pointerId: 1, clientY: 300 });
}

beforeEach(async () => {
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  await i18n.changeLanguage("de");
});
afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.removeItem(READING_TRACKING_KEY);
  localStorage.removeItem(READING_FAB_KEY);
  Reflect.deleteProperty(document, "elementFromPoint");
});

describe("ChapterPage reading progress", () => {
  it("links the progress line to the overview at this chapter", async () => {
    stubServer(true, [1]);
    renderPage();
    await ready();
    expect(screen.getByRole("link", { name: "Übersicht" })).toHaveAttribute(
      "href",
      "/reading?book=43&chapter=3",
    );
  });

  it("shows saved progress and ticks a verse by click and by keyboard", async () => {
    const server = stubServer(true, [1, 2]);
    renderPage();
    await ready();
    expect(screen.getByText("2 von 6 Versen gelesen")).toBeInTheDocument();
    await userEvent.click(number(3));
    expect(pressed()).toEqual([1, 2, 3]);
    number(4).focus();
    await userEvent.keyboard(" ");
    expect(pressed()).toEqual([1, 2, 3, 4]);
    await waitFor(() =>
      expect(server.puts).toEqual([
        { verses: [3], read: true, passId: 7, language: "de" },
        { verses: [4], read: true, passId: 7, language: "de" },
      ]),
    );
  });

  it("marks a dragged range with one request and takes it back with undo", async () => {
    const server = stubServer(true);
    renderPage();
    await ready();
    drag(2, 5);
    expect(pressed()).toEqual([2, 3, 4, 5]);
    expect(server.puts).toHaveLength(0);
    fireEvent.pointerUp(number(2), { pointerId: 1 });
    expect(await screen.findByText("Verse 2–5 gelesen")).toBeInTheDocument();
    await waitFor(() => expect(server.read.size).toBe(4));
    await userEvent.click(screen.getByRole("button", { name: "Rückgängig" }));
    expect(pressed()).toEqual([]);
    await waitFor(() => expect(server.read.size).toBe(0));
  });

  it("restores the old state when the browser cancels the drag", async () => {
    const server = stubServer(true, [1]);
    renderPage();
    await ready();
    drag(1, 4);
    expect(pressed()).toEqual([]);
    fireEvent.pointerCancel(number(1), { pointerId: 1 });
    expect(pressed()).toEqual([1]);
    expect(server.puts).toHaveLength(0);
  });

  it("extends to the clicked verse with Shift", async () => {
    stubServer(true);
    renderPage();
    await ready();
    const user = userEvent.setup();
    await user.click(number(2));
    await user.keyboard("{Shift>}");
    await user.click(number(5));
    await user.keyboard("{/Shift}");
    expect(pressed()).toEqual([2, 3, 4, 5]);
  });

  it("re-renders only the ticked verse", async () => {
    stubServer(true);
    renderPage();
    await ready();
    await screen.findByText("0 von 6 Versen gelesen");
    renders.labels.length = 0;
    await userEvent.click(number(3));
    expect(new Set(renders.labels.filter((l) => /^Vers \d gelesen$/.test(l)))).toEqual(
      new Set(["Vers 3 gelesen"]),
    );
  });

  it("previews and marks the unread run up to a verse; gaps and the resume line stay", async () => {
    const server = stubServer(true, [1, 3]);
    const { container } = renderPage();
    await ready();
    const lit = (kind: string) =>
      [...container.querySelectorAll(`[data-reading-${kind}]`)].map(
        (e) => e.closest("[data-verse]")?.id,
      );
    expect(lit("resume")).toEqual(["v2"]);
    const upTo = screen.getByRole("button", { name: "Bis Vers 6 gelesen" });
    await userEvent.hover(upTo);
    expect(lit("preview")).toEqual(["v4", "v5", "v6"]);
    await userEvent.click(upTo);
    expect(pressed()).toEqual([1, 3, 4, 5, 6]);
    expect(lit("preview")).toEqual([]);
    expect(lit("resume")).toEqual(["v2"]);
    await waitFor(() => expect(server.puts.map((p) => p.verses)).toEqual([[4, 5, 6]]));
  });

  it("moves the focus to the verse number when the button is used by keyboard", async () => {
    stubServer(true);
    renderPage();
    await ready();
    screen.getByRole("button", { name: "Bis Vers 2 gelesen" }).focus();
    await userEvent.keyboard("{Enter}");
    expect(pressed()).toEqual([1, 2]);
    expect(number(2)).toHaveFocus();
  });

  it("reloads the chapter and says so when saving fails", async () => {
    const server = stubServer(true, [1]);
    renderPage();
    await ready();
    server.fail = true;
    await userEvent.click(number(2));
    expect(
      await screen.findByText("Der Lesefortschritt konnte nicht gespeichert werden."),
    ).toBeInTheDocument();
    await waitFor(() => expect(pressed()).toEqual([1]));
  });

  it("is absent for anonymous readers and can be switched off", async () => {
    stubServer(false);
    const { container, unmount } = renderPage();
    await screen.findByText("Wort1");
    await userEvent.click(screen.getByRole("button", { name: "Kapitelmenü" }));
    expect(screen.getByRole("menuitem", { name: "Notiz zum Kapitel" })).toBeInTheDocument();
    expect(screen.queryByRole("menuitemcheckbox", { name: "Lesefortschritt" })).toBeNull();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("button", { name: "Vers 1 gelesen" })).toBeNull();
    // without tracking the number chooses its verse
    expect(container.querySelector("#v1")).toHaveAttribute("data-active");
    await userEvent.click(screen.getByRole("button", { name: "Vers 2" }));
    expect(container.querySelector("#v2")).toHaveAttribute("data-active");
    expect(container.querySelector("#v1")).not.toHaveAttribute("data-active");
    unmount();

    stubServer(true);
    renderPage();
    await ready();
    await userEvent.click(screen.getByRole("button", { name: "Kapitelmenü" }));
    const tracking = screen.getByRole("menuitemcheckbox", { name: "Lesefortschritt" });
    expect(tracking).toHaveAttribute("aria-checked", "true");
    await userEvent.click(tracking);
    expect(screen.queryByRole("menu")).toBeNull();
    expect(screen.queryByRole("button", { name: "Vers 1 gelesen" })).toBeNull();
    expect(localStorage.getItem(READING_TRACKING_KEY)).toBe("false");
  });
});

describe("ChapterPage floating button", () => {
  const fab = () => document.querySelector<HTMLElement>(".reading-fab") as HTMLElement;
  const ring = () => screen.queryByRole("menu", { name: /^Lesefortschritt: / });
  const item = (name: string) => screen.getByRole("menuitem", { name });
  const preview = () =>
    [...document.querySelectorAll("[data-reading-preview]")].map(
      (e) => e.closest("[data-verse]")?.id,
    );
  const rect = (bottom: number) => ({ top: bottom - 40, bottom, left: 0, width: 0 }) as DOMRect;

  /** Verses end at 200, 400, … px; the viewport is 768 px high, so verse 3 is the last fully visible one. */
  function layOutVerses() {
    vi.spyOn(Element.prototype, "getBoundingClientRect").mockImplementation(function (
      this: Element,
    ) {
      const verse = Number(this.closest("[data-verse]")?.getAttribute("data-verse"));
      return rect(verse ? verse * 200 : 0);
    });
  }
  afterEach(() => {
    vi.restoreAllMocks();
  });

  async function open(read: number[] = []) {
    localStorage.setItem(READING_FAB_KEY, "right");
    const server = stubServer(true, read);
    const page = renderPage();
    await ready();
    return { server, ...page };
  }

  it("is off by default and is set in the reader, per device", async () => {
    stubServer(true);
    renderPage();
    await ready();
    expect(fab()).toBeNull();
    const setting = screen.getByRole("combobox", { name: "Schwebeknopf:" });
    expect(setting).toHaveValue("off");
    await userEvent.selectOptions(setting, "Links");
    expect(fab()).toHaveAttribute("data-position", "left");
    expect(localStorage.getItem(READING_FAB_KEY)).toBe("left");
    await userEvent.selectOptions(setting, "Aus");
    expect(fab()).toBeNull();
  });

  it("marks the resume point by tap and by keyboard, then opens the next chapter", async () => {
    const { server, path } = await open([1, 2, 3, 6]);
    expect(fab()).toHaveAccessibleName("Vers 4 als gelesen markieren");
    expect(fab()).toHaveTextContent("4");
    await userEvent.click(fab());
    fab().focus();
    await userEvent.keyboard("{Enter}");
    expect(pressed()).toEqual([1, 2, 3, 4, 5, 6]);
    await waitFor(() => expect(server.puts.map((p) => p.verses)).toEqual([[4], [5]]));
    expect(fab()).toHaveAccessibleName("Kapitel gelesen, weiter zu Johannes 4");
    expect(path()).toBe("/bible/43/3");
    await userEvent.click(fab());
    expect(path()).toBe("/bible/43/4");
  });

  it("previews and marks up to the last fully visible verse with the keyboard", async () => {
    const { server, path } = await open([1]);
    layOutVerses();
    fab().focus();
    await userEvent.keyboard("{ArrowUp}");
    expect(item("Verse 2–3 gelesen")).toHaveFocus();
    expect(preview()).toEqual(["v2", "v3"]);
    await userEvent.keyboard("{ArrowRight}");
    expect(preview()).toEqual(["v2", "v3", "v4", "v5", "v6"]);
    await userEvent.keyboard("{ArrowLeft}{Enter}");
    expect(ring()).toBeNull();
    expect(preview()).toEqual([]);
    expect(pressed()).toEqual([1, 2, 3]);
    expect(fab()).toHaveFocus();
    expect(path()).toBe("/bible/43/3");
    await waitFor(() => expect(server.puts.map((p) => p.verses)).toEqual([[2, 3]]));
  });

  it("does not count a verse behind the sheet of the open word as visible", async () => {
    await open();
    layOutVerses();
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockImplementation(function (
      this: HTMLElement,
    ) {
      return this.hasAttribute("data-study-sheet") ? 200 : 0;
    });
    vi.spyOn(window, "scrollBy").mockImplementation(() => {});
    fireEvent.click(document.querySelector("#v1 [data-word-trigger]") as HTMLElement);
    fireEvent.contextMenu(fab(), { button: 2 });
    expect(item("Verse 1–2 gelesen")).toBeInTheDocument();
  });

  it("marks the whole chapter, takes it back and goes to the resume point", async () => {
    await open([1, 2]);
    fireEvent.contextMenu(fab(), { button: 2 });
    expect(item("Nichts rückgängig zu machen")).toHaveAttribute("aria-disabled", "true");
    fireEvent.click(item("Ganzes Kapitel gelesen"));
    expect(pressed()).toEqual([1, 2, 3, 4, 5, 6]);
    fireEvent.contextMenu(fab(), { button: 2 });
    expect(item("Kapitel gelesen")).toHaveAttribute("aria-disabled", "true");
    fireEvent.click(item("Letzte Änderung rückgängig machen"));
    expect(pressed()).toEqual([1, 2]);
    fireEvent.contextMenu(fab(), { button: 2 });
    fireEvent.click(item("Zu Vers 3"));
    expect(ring()).toBeNull();
    expect(number(3)).toHaveFocus();
    expect(window.HTMLElement.prototype.scrollIntoView).toHaveBeenCalled();
  });

  it("does not re-render the page on a tick or while the ring is open", async () => {
    await open();
    await screen.findByText("0 von 6 Versen gelesen");
    renders.labels.length = 0;
    await userEvent.click(fab());
    fab().focus();
    await userEvent.keyboard("{ArrowUp}{ArrowRight}{ArrowRight}{Escape}");
    // the tracking button is rendered by ChapterPage itself
    expect(renders.labels).not.toContain("Lesefortschritt");
    expect(renders.labels).toContain("Schließen");
    expect(renders.labels).toContain("Vers 2 als gelesen markieren");
  });

  const verseRing = () => screen.queryByRole("dialog", { name: "Verse im Ring markieren" });
  const segment = (verse: number) =>
    screen.getByRole("checkbox", { name: `Vers ${verse} gelesen` });

  it("opens the verse ring from the action ring, marks there and takes it back", async () => {
    const { server, path } = await open([1]);
    fab().focus();
    await userEvent.keyboard("{ArrowUp}{ArrowRight}{ArrowRight}{Enter}");
    expect(ring()).toBeNull();
    expect(verseRing()).toBeInTheDocument();
    expect(segment(2)).toHaveFocus();
    await userEvent.keyboard("{ArrowRight} {ArrowLeft}{Escape}");
    expect(verseRing()).toBeNull();
    expect(fab()).toHaveFocus();
    expect(pressed()).toEqual([1, 3]);
    await userEvent.keyboard("{ArrowUp}{End}{Enter}");
    expect(pressed()).toEqual([1]);
    expect(path()).toBe("/bible/43/3");
    await waitFor(() =>
      expect(server.puts.map((p) => [p.verses, p.read])).toEqual([
        [[3], true],
        [[3], false],
      ]),
    );
  });

  it("does not re-render the page on a tick in the verse ring", async () => {
    await open();
    await screen.findByText("0 von 6 Versen gelesen");
    fireEvent.contextMenu(fab(), { button: 2 });
    fireEvent.click(item("Einzelne Verse im Ring markieren"));
    renders.labels.length = 0;
    fireEvent.click(segment(2));
    expect(pressed()).toEqual([2]);
    expect(renders.labels).not.toContain("Lesefortschritt");
    // of the number columns only the ticked one
    expect(renders.labels.filter((l) => /^Vers \d+ gelesen$/.test(l))).toEqual(["Vers 2 gelesen"]);
  });
});
