import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { BibleStructureBook } from "@/lib/bible/types";
import { READING_TRACKING_KEY } from "@/lib/reading/settings";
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
  Reflect.deleteProperty(document, "elementFromPoint");
});

describe("ChapterPage reading progress", () => {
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
    expect(screen.queryByRole("button", { name: "Lesefortschritt" })).toBeNull();
    expect(within(container.querySelector("#v1") as HTMLElement).getByText("1").tagName).toBe(
      "SUP",
    );
    unmount();

    stubServer(true);
    renderPage();
    await ready();
    await userEvent.click(screen.getByRole("button", { name: "Lesefortschritt" }));
    expect(screen.queryByRole("button", { name: "Vers 1 gelesen" })).toBeNull();
    expect(localStorage.getItem(READING_TRACKING_KEY)).toBe("false");
  });
});
