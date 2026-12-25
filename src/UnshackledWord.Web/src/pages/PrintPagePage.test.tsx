import { QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { memo } from "react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { BibleStructureBook, GetBookTextResponse } from "@/lib/bible/types";
import type {
  PageStart,
  PendingSuggestion,
  PrintPageData,
  PrintProposal,
  SavePrintPageRequest,
} from "@/lib/printLayouts/page";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { testQueryClient } from "@/test/agentFixtures";
import { json, me } from "@/test/authHelpers";
import { PrintPagePage } from "./PrintPagePage";

vi.mock("@/lib/bible/bookMeasure", async () => ({
  measureBookText: (await import("@/test/fixtures/bookMeasure")).measureFromTable,
}));

const renders = vi.hoisted(() => ({ words: 0, pages: 0 }));
vi.mock("./printLayouts/editor/EditorWord", async (original) => {
  const actual = await original<typeof import("./printLayouts/editor/EditorWord")>();
  return {
    EditorWord: memo((props: Parameters<typeof actual.EditorWord>[0]) => {
      renders.words++;
      return <actual.EditorWord {...props} />;
    }),
  };
});
vi.mock("@/components/BookPage", async (original) => {
  const actual = await original<typeof import("@/components/BookPage")>();
  return {
    BookPage: memo((props: Parameters<typeof actual.BookPage>[0]) => {
      renders.pages++;
      return <actual.BookPage {...props} />;
    }),
  };
});

const book = (id: number, nameDe: string): BibleStructureBook => ({
  id,
  testament: "nt",
  nameDe,
  nameEn: `${nameDe} (en)`,
  abbreviationDe: nameDe,
  abbreviationEn: nameDe,
  versesPerChapter: [10],
});
const books = [book(49, "Epheser"), book(50, "Philipper"), book(51, "Kolosser")];
const ref = (bookId: number, verse: number) => bookId * 1_000_000 + 1000 + verse;
/** Ten verses of 20 words per book; word v.p is named after its book, verse and position. */
const textOf = (bibleBookId: number): GetBookTextResponse => ({
  bibleBookId,
  verses: Array.from({ length: 10 }, (_, v) => ({
    hebRefId: ref(bibleBookId, v + 1),
    chapter: 1,
    verse: v + 1,
    words: Array.from({ length: 20 }, (_, i) => `B${bibleBookId}v${v + 1}w${i + 1}`),
  })),
});

/** All 600 words as keys, in reading order: the made up edition has two columns of 100 words per page. */
const keys = books.flatMap((b) =>
  Array.from({ length: 200 }, (_, i) => ref(b.id, Math.floor(i / 20) + 1) * 1000 + (i % 20) + 1),
);
const nameOfKey = (key: number) =>
  `B${Math.floor(key / 1_000_000_000)}v${Math.floor(key / 1000) % 1000}w${key % 1000}`;

const layout: PrintLayout = {
  id: 3,
  name: "Taschenausgabe",
  firstPage: 1,
  lastPage: 6,
  columnsPerPage: 2,
  linesPerColumn: 30,
  columnWidthEm: 24,
  versePerLine: false,
  bookStart: "continuous",
  evenPagesLeft: true,
  openEstimatedPages: false,
  chapterInMargin: false,
  indentParagraphs: false,
  versePerLineChapters: "",
  state: "active",
  isbns: [],
  recordedPages: 0,
  updatedAt: "2026-12-25T10:00:00Z",
};

/** The server: recorded starts by "page.column", estimates of 50 words a column otherwise. */
const server = {
  edition: layout,
  starts: new Map<string, number>(),
  updated: new Map<number, string>(),
  lines: new Map<number, number>(),
  breaks: new Map<number, number>(),
  who: "maintainer" as "anonymous" | "user" | "maintainer",
  /** The next write answers this. */
  refuse: undefined as { status: number; body: unknown } | undefined,
  saved: [] as { page: number; body: SavePrintPageRequest }[],
  /** The user's waiting suggestion by page. */
  pending: new Map<number, PendingSuggestion>(),
  /** `GET printLayouts/proposals/mine`. */
  mine: [] as PrintProposal[],
  /** A write waits for this before it answers. */
  hold: undefined as Promise<void> | undefined,
  cleared: [] as string[],
};
let version = 0;

function startOf(page: number, column: number): PageStart {
  const recorded = server.starts.get(`${page}.${column}`);
  const slot = (page - 1) * server.edition.columnsPerPage + column - 1;
  const key = recorded ?? (keys[Math.min(slot * 50, keys.length - 1)] as number);
  return {
    page,
    column,
    hebRefId: Math.floor(key / 1000),
    position: key % 1000,
    quotedWord: nameOfKey(key),
    estimated: recorded === undefined,
  };
}

function pageData(page: number): PrintPageData {
  const columns = Array.from({ length: server.edition.columnsPerPage }, (_, i) =>
    startOf(page, i + 1),
  );
  const from = columns[0] as PageStart;
  const nextPage = page < server.edition.lastPage ? startOf(page + 1, 1) : undefined;
  const to = nextPage ? nextPage.hebRefId * 1000 + nextPage.position : Number.MAX_SAFE_INTEGER;
  return {
    printLayoutId: 3,
    page,
    updatedAt: server.updated.get(page),
    lineCount: server.lines.get(page),
    columns,
    nextPage,
    pending: server.pending.get(page),
    breaks: [...server.breaks]
      .filter(([key]) => key >= from.hebRefId * 1000 + from.position && key < to)
      .map(([key, emptyLinesBefore]) => ({
        hebRefId: Math.floor(key / 1000),
        position: key % 1000,
        emptyLinesBefore,
        quotedWord: nameOfKey(key),
      })),
  };
}

function write(page: number, body: SavePrintPageRequest) {
  for (let column = 1; column <= server.edition.columnsPerPage; column++) {
    server.starts.delete(`${page}.${column}`);
  }
  for (const c of body.columns) {
    server.starts.set(`${page}.${c.column}`, c.hebRefId * 1000 + c.position);
  }
  if (body.nextPage) {
    server.starts.set(`${page + 1}.1`, body.nextPage.hebRefId * 1000 + body.nextPage.position);
  }
  if (body.lineCount === null) server.lines.delete(page);
  else server.lines.set(page, body.lineCount);
  server.breaks.clear();
  for (const b of body.breaks) {
    server.breaks.set(b.hebRefId * 1000 + b.position, b.emptyLinesBefore);
  }
  server.updated.set(page, `2026-12-25T11:00:0${++version}Z`);
}

/** A user's write: a suggestion, or nothing if it is the page as it stands. */
function propose(page: number, body: SavePrintPageRequest) {
  const { updatedAt: _, ...content } = body;
  const now = pageData(page);
  const stored = now.columns
    .filter((c) => !c.estimated)
    .map(({ column, hebRefId, position }) => ({ column, hebRefId, position }));
  if (
    !content.nextPage &&
    content.lineCount === (now.lineCount ?? null) &&
    JSON.stringify(content.columns) === JSON.stringify(stored) &&
    content.breaks?.length === now.breaks.length
  ) {
    server.pending.delete(page);
    return json(pageData(page));
  }
  const createdAt = "2026-12-25T11:30:00Z";
  server.pending.set(page, { id: 9, content, createdAt, stale: false });
  return json(
    {
      proposal: {
        id: 9,
        printLayoutId: 3,
        printLayoutName: layout.name,
        page,
        state: "pending",
        content,
        createdAt,
      },
    },
    202,
  );
}

function stubFetch() {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = new URL(String(input), "http://localhost");
      const path = url.pathname.replace(/^\/api/, "");
      const method = init?.method ?? "GET";
      if (path === "/auth/me") {
        return server.who === "anonymous"
          ? new Response("", { status: 401 })
          : json({ ...me, roles: server.who === "maintainer" ? ["user", "maintainer"] : ["user"] });
      }
      if (path === "/meta-bible/structure") return json({ books });
      if (path === "/printLayouts/3") return json(server.edition);
      if (path === "/printLayouts/proposals/mine") return json({ proposals: server.mine });
      const text = path.match(/^\/elberfelder\/bookText\/(\d+)$/);
      if (text) return json(textOf(Number(text[1])));
      const at = path.match(/^\/printLayouts\/3\/pages\/(\d+)$/);
      if (at) {
        const page = Number(at[1]);
        if (method !== "GET") await server.hold;
        if (method !== "GET" && server.refuse) {
          const { status, body } = server.refuse;
          server.refuse = undefined;
          return json(body, status);
        }
        if (method === "PUT") {
          const body = JSON.parse(init?.body as string) as SavePrintPageRequest;
          server.saved.push({ page, body });
          if (server.who !== "maintainer") return propose(page, body);
          write(page, body);
        } else if (method === "DELETE") {
          server.cleared.push(url.search);
          for (const column of [1, 2]) server.starts.delete(`${page}.${column}`);
          server.lines.delete(page);
          server.updated.delete(page);
        }
        if (page < 1 || page > 6) return json({ code: "pageOutOfRange" }, 400);
        return json(pageData(page));
      }
      return new Response("{}", { status: 404 });
    }),
  );
}

let router: ReturnType<typeof createMemoryRouter>;
let client: ReturnType<typeof testQueryClient>;

function show(path = "/edit/print-layouts/3/2") {
  router = createMemoryRouter(
    [
      { path: "/edit/print-layouts/:id/:page", element: <PrintPagePage /> },
      { path: "/print-layouts/:id", element: <p>edition page</p> },
      { path: "/login", element: <p>login page</p> },
    ],
    { initialEntries: [path] },
  );
  client = testQueryClient();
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

const textRegion = () => screen.getByRole("region", { name: "Bibeltext zum Anklicken" });
const word = (name: string) =>
  textRegion().querySelector<HTMLElement>(
    `[data-word="${keys.find((k) => nameOfKey(k) === name)}"]`,
  ) as HTMLElement;
const ready = async (page: number) => {
  await waitFor(() => expect(router.state.location.pathname).toBe(`/edit/print-layouts/3/${page}`));
  // the preview of this page, not of the one before
  await screen.findByRole("region", { name: new RegExp(`^Seite ${page}:`) });
  await waitFor(() =>
    expect(screen.getByLabelText("Seite im Buch vor dir")).toHaveValue(`${page}`),
  );
};
const tool = (name: RegExp) =>
  within(screen.getByRole("group", { name: "Was der nächste Klick setzt" })).getByRole("button", {
    name,
  });
const button = (name: string | RegExp) => screen.getByRole("button", { name });
const save = () => button("Seite speichern");

beforeEach(async () => {
  localStorage.clear();
  await i18n.changeLanguage("de");
  server.edition = layout;
  server.starts.clear();
  server.updated.clear();
  server.lines.clear();
  server.breaks.clear();
  server.who = "maintainer";
  server.refuse = undefined;
  server.saved.length = 0;
  server.pending.clear();
  server.mine = [];
  server.hold = undefined;
  server.cleared.length = 0;
  renders.words = 0;
  renders.pages = 0;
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
  stubFetch();
});
afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

describe("record a page", () => {
  it("records three pages in a row with seven clicks on words", async () => {
    const user = userEvent.setup();
    show("/edit/print-layouts/3/2");
    await ready(2);
    let clicks = 0;
    const click = async (name: string) => {
      clicks++;
      await user.click(word(name));
    };

    // the first page: three clicks
    expect(tool(/Linke Spalte/)).toHaveAttribute("aria-pressed", "true");
    await click("B49v6w3");
    expect(tool(/Rechte Spalte/)).toHaveAttribute("aria-pressed", "true");
    await click("B49v8w5");
    expect(tool(/Nächste Seite/)).toHaveAttribute("aria-pressed", "true");
    await click("B50v1w2");
    await user.click(save());

    // the following ones: two each, the left column is already set
    await ready(3);
    expect(tool(/Linke Spalte/)).toHaveTextContent("„B50v1w2“ (Philipper 1,1)");
    expect(tool(/Rechte Spalte/)).toHaveAttribute("aria-pressed", "true");
    await click("B50v3w1");
    await click("B50v6w4");
    await user.click(save());
    await ready(4);
    expect(tool(/Rechte Spalte/)).toHaveAttribute("aria-pressed", "true");
    await click("B50v9w7");
    await click("B51v2w1");
    await user.click(save());
    await ready(5);

    expect(clicks).toBe(7);
    expect(server.saved.map((s) => s.page)).toEqual([2, 3, 4]);
    expect([...server.starts].map(([at, key]) => `${at} ${nameOfKey(key)}`)).toEqual(
      expect.arrayContaining([
        "2.1 B49v6w3",
        "2.2 B49v8w5",
        "3.1 B50v1w2",
        "3.2 B50v3w1",
        "4.1 B50v6w4",
        "4.2 B50v9w7",
        "5.1 B51v2w1",
      ]),
    );
    expect(server.saved[0]?.body.updatedAt).toBeUndefined();
    expect(server.saved[0]?.body.nextPage).toEqual({ hebRefId: ref(50, 1), position: 2 });
  }, 20_000);

  it("shows marks, the preview and the lines of each column", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    expect(word("B49v6w3")).toHaveAccessibleName("B49v6w3 – S. 2 links");
    const preview = screen.getByRole("region", { name: "Vorschau" });
    expect(preview).toHaveTextContent(/Spalte 1: \d+ von 30 Zeilen/);
    expect(preview).toHaveTextContent(/Spalte 2: \d+ von 30 Zeilen \(geschätzt\)/);
    expect(within(preview).getByRole("region", { name: /Seite 2/ })).toHaveTextContent("B49v6w3");
    // every line has its number, for the eye only
    const ruler = preview.querySelector(".book-ruler");
    expect(ruler).toHaveAttribute("aria-hidden", "true");
    expect([...(ruler?.children ?? [])].map((line) => Number(line.textContent))).toEqual(
      Array.from({ length: 30 }, (_, i) => i + 1),
    );
  });

  it("keeps saving and undoing in the bar that stays in sight", async () => {
    show();
    await ready(2);
    const bar = document.querySelector(".print-editor-bar") as HTMLElement;
    expect(within(bar).getByRole("button", { name: "Rückgängig" })).toBeDisabled();
    expect(bar).toContainElement(save());
  });

  it("sends the next page only when it was set, and only recorded columns", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    await user.click(save());
    await waitFor(() => expect(server.saved).toHaveLength(1));
    expect(server.saved[0]?.body).toEqual({
      columns: [{ column: 1, hebRefId: ref(49, 6), position: 3 }],
      breaks: [],
      lineCount: null,
    });
    // stays on the page, nothing unsaved
    await waitFor(() => expect(save()).toBeDisabled());
    expect(router.state.location.pathname).toBe("/edit/print-layouts/3/2");
  });

  it("undoes a click and changes a start that was set", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    await user.click(button("Rückgängig"));
    expect(tool(/Linke Spalte/)).toHaveAttribute("aria-pressed", "true");
    expect(tool(/Linke Spalte/)).toHaveTextContent("geschätzt");
    expect(save()).toBeDisabled();
    await user.click(word("B49v6w3"));
    await user.click(tool(/Linke Spalte/));
    await user.click(word("B49v6w9"));
    expect(tool(/Linke Spalte/)).toHaveTextContent("B49v6w9");
    await user.keyboard("{Control>}z{/Control}");
    expect(tool(/Linke Spalte/)).toHaveTextContent("B49v6w3");
  });

  it("has one step fewer in an edition with one column", async () => {
    server.edition = { ...layout, columnsPerPage: 1 };
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(word("B49v3w1"));
    expect(tool(/Nächste Seite/)).toHaveAttribute("aria-pressed", "true");
    expect(screen.queryByRole("button", { name: /Spalte beginnt/ })).not.toBeInTheDocument();
  });

  it("has no next page on the last page", async () => {
    show("/edit/print-layouts/3/6");
    await ready(6);
    expect(screen.queryByRole("button", { name: /Nächste Seite beginnt/ })).not.toBeInTheDocument();
  });

  it("keeps a page with two paragraphs and a short line count unchanged", async () => {
    const user = userEvent.setup();
    server.starts.set("2.1", keys[100] as number);
    server.starts.set("2.2", keys[150] as number);
    server.breaks.set(keys[120] as number, 2);
    server.breaks.set(keys[170] as number, 0);
    server.lines.set(2, 28);
    server.updated.set(2, "2026-12-25T10:30:00Z");
    show();
    await ready(2);
    expect(screen.getByLabelText("Zeilen dieser Seite")).toHaveValue("28");
    expect(save()).toBeDisabled();
    await user.click(tool(/Linke Spalte/));
    await user.click(word(nameOfKey(keys[101] as number)));
    await user.click(save());
    await waitFor(() => expect(server.saved).toHaveLength(1));
    expect(server.saved[0]?.body).toMatchObject({
      updatedAt: "2026-12-25T10:30:00Z",
      lineCount: 28,
      breaks: [
        { hebRefId: ref(49, 7), position: 1, emptyLinesBefore: 2 },
        { hebRefId: ref(49, 9), position: 11, emptyLinesBefore: 0 },
      ],
    });
  });

  it("chooses what to set with the digits 1 to 4", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    const chosen = (name: RegExp) => expect(tool(name)).toHaveAttribute("aria-pressed", "true");
    for (const [key, name] of [
      ["4", /Neuer Absatz/],
      ["3", /Nächste Seite/],
      ["2", /Rechte Spalte/],
      ["1", /Linke Spalte/],
    ] as const) {
      await user.keyboard(key);
      chosen(name);
      expect(tool(name)).toHaveAttribute("aria-keyshortcuts", key);
    }
    // also while the focus is in the text
    await user.click(word("B49v6w3"));
    await user.keyboard("4");
    chosen(/Neuer Absatz/);

    // a digit typed into a field or a list stays there, and one with Ctrl belongs to the browser
    await user.type(screen.getByLabelText("Zeilen dieser Seite"), "31");
    expect(screen.getByLabelText("Zeilen dieser Seite")).toHaveValue("31");
    screen.getByLabelText("Leere Zeilen davor:").focus();
    await user.keyboard("2");
    tool(/Neuer Absatz/).focus();
    await user.keyboard("{Control>}1{/Control}");
    chosen(/Neuer Absatz/);
  });

  it("turns the page with + and -", async () => {
    const user = userEvent.setup();
    const confirm = vi.spyOn(window, "confirm").mockReturnValue(false);
    show();
    await ready(2);
    await user.keyboard("+");
    await ready(3);
    await waitFor(() => expect(document.activeElement).toHaveAttribute("data-word"));
    await user.keyboard("-");
    await ready(2);

    // typed into a field it stays there
    await user.type(screen.getByLabelText("Zeilen dieser Seite"), "-");
    expect(screen.getByLabelText("Zeilen dieser Seite")).toHaveValue("-");
    expect(router.state.location.pathname).toBe("/edit/print-layouts/3/2");

    // unsaved clicks are asked about, like with the buttons
    await user.click(word("B49v6w3"));
    await user.keyboard("+");
    await waitFor(() => expect(confirm).toHaveBeenCalled());
    expect(router.state.location.pathname).toBe("/edit/print-layouts/3/2");
  });

  it("does not turn beyond the last page", async () => {
    const user = userEvent.setup();
    show("/edit/print-layouts/3/6");
    await ready(6);
    await user.keyboard("+");
    expect(router.state.location.pathname).toBe("/edit/print-layouts/3/6");
  });

  it("keeps the digit of a tool on the last page, which has no next one", async () => {
    const user = userEvent.setup();
    show("/edit/print-layouts/3/6");
    await ready(6);
    await user.keyboard("4");
    expect(tool(/Neuer Absatz/)).toHaveAttribute("aria-pressed", "true");
    await user.keyboard("3");
    expect(tool(/Neuer Absatz/)).toHaveAttribute("aria-pressed", "true");
  });

  it("sets and removes paragraphs with empty lines", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(tool(/Neuer Absatz/));
    await user.selectOptions(screen.getByLabelText("Leere Zeilen davor:"), "3");
    await user.click(word("B49v4w2"));
    await user.click(word("B49v5w2"));
    expect(tool(/Neuer Absatz/)).toHaveTextContent("2 Absätze");
    expect(word("B49v4w2")).toHaveAccessibleName("B49v4w2 – ¶ +3");
    await user.click(button("Absatz vor „B49v5w2“ (Epheser 1,5) entfernen"));
    await user.click(word("B49v4w2"));
    expect(tool(/Neuer Absatz/)).toHaveTextContent("0 Absätze");
  });

  it("starts every verse of the page on a new line, and lets single ones go again", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(tool(/Neuer Absatz/));
    const every = () => button("Jeden Vers auf neue Zeile");
    // where the page begins and ends is only estimated
    expect(every()).toBeDisabled();
    expect(every()).toHaveAccessibleDescription(/müssen der Anfang/);

    await user.click(tool(/Linke Spalte/));
    await user.click(word("B49v6w3"));
    await user.click(word("B49v8w1"));
    await user.click(word("B50v2w5"));
    await user.click(tool(/Neuer Absatz/));
    await user.click(word("B49v7w1"));
    await user.selectOptions(screen.getByLabelText("Leere Zeilen davor:"), "1");
    await user.click(every());
    // verses 7 to 10 and 2 of the next book: not 6, which began before the page, nor the first of a chapter
    expect(tool(/Neuer Absatz/)).toHaveTextContent("5 Absätze");
    expect(word("B49v7w1")).toHaveAccessibleName("B49v7w1 – ¶ +0");
    expect(word("B49v9w1")).toHaveAccessibleName("B49v9w1 – ¶ +1");
    expect(word("B50v1w1")).toHaveAccessibleName("B50v1w1");
    expect(every()).toBeDisabled();

    // one click takes one away, one undo all that the button set
    await user.click(word("B49v9w1"));
    expect(tool(/Neuer Absatz/)).toHaveTextContent("4 Absätze");
    await user.click(button("Rückgängig"));
    await user.click(button("Rückgängig"));
    expect(tool(/Neuer Absatz/)).toHaveTextContent("1 Absatz");
    await user.click(every());

    // the page turns out shorter: what lies behind it is not sent
    await user.click(tool(/Nächste Seite/));
    await user.click(word("B49v9w5"));
    expect(tool(/Neuer Absatz/)).toHaveTextContent("3 Absätze");
    await user.click(save());
    await waitFor(() => expect(server.saved).toHaveLength(1));
    expect(server.saved[0]?.body.breaks).toEqual([
      { hebRefId: ref(49, 7), position: 1, emptyLinesBefore: 0 },
      { hebRefId: ref(49, 8), position: 1, emptyLinesBefore: 1 },
      { hebRefId: ref(49, 9), position: 1, emptyLinesBefore: 1 },
    ]);
  });

  it("says how many lines are too many", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    expect(screen.queryByText(/zu lang/)).not.toBeInTheDocument();
    await user.type(screen.getByLabelText("Zeilen dieser Seite"), "3");
    expect((await screen.findAllByText(/\d+ Zeilen zu lang/)).length).toBeGreaterThan(0);
    const preview = screen.getByRole("region", { name: "Vorschau" });
    expect(preview).toHaveTextContent(/Spalte 1: \d+ von 3 Zeilen/);
    expect(preview).toHaveTextContent(/Spalte 2: \d+ von 3 Zeilen/);
  });

  it("warns before leaving with unsaved clicks", async () => {
    const user = userEvent.setup();
    const confirm = vi.spyOn(window, "confirm").mockReturnValue(false);
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    await user.click(button("Nächste Seite"));
    await waitFor(() => expect(confirm).toHaveBeenCalled());
    expect(router.state.location.pathname).toBe("/edit/print-layouts/3/2");
    confirm.mockReturnValue(true);
    await user.click(button("Nächste Seite"));
    await ready(3);
  });

  it("opens the typed page and refuses one outside the edition", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    const field = screen.getByLabelText("Seite im Buch vor dir");
    await user.clear(field);
    await user.type(field, "9{Enter}");
    expect(screen.getByText("Die Ausgabe hat die Seiten 1 bis 6.")).toBeInTheDocument();
    await user.clear(field);
    await user.type(field, "4{Enter}");
    await ready(4);
  });

  it("says pageOutOfRange for an address outside the edition", async () => {
    show("/edit/print-layouts/3/40");
    expect(await screen.findByText("Die Ausgabe hat die Seiten 1 bis 6.")).toBeInTheDocument();
  });

  it("reaches the words with one tab stop and the arrow keys", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    const stops = () => textRegion().querySelectorAll('[tabindex="0"]');
    expect(stops()).toHaveLength(1);
    const start = word(nameOfKey(keys[100] as number));
    start.focus();
    await user.keyboard("{ArrowRight}{ArrowRight}");
    expect(document.activeElement).toBe(word(nameOfKey(keys[102] as number)));
    await user.keyboard("{ArrowDown}");
    expect(document.activeElement).toBe(word(nameOfKey(keys[120] as number)));
    await user.keyboard("{ArrowUp}");
    expect(document.activeElement).toBe(word(nameOfKey(keys[100] as number)));
    await user.keyboard("{End}");
    expect(document.activeElement).toBe(word(nameOfKey(keys[200] as number)));
    await user.keyboard("{Enter}");
    expect(tool(/Linke Spalte/)).toHaveTextContent("B50v1w1");
    expect(stops()).toHaveLength(1);
  });

  it("renders only the words that a click changes", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    const shown = textRegion().querySelectorAll("[data-word]").length;
    expect(shown).toBeLessThan(keys.length);
    await user.click(word("B49v6w3"));
    renders.words = 0;
    renders.pages = 0;
    await user.click(tool(/Nächste Seite/));
    expect(renders.words).toBe(0);
    expect(renders.pages).toBe(0);
    await user.click(word("B50v2w2"));
    // the old and the new next page, the words between them leave or join the page, the roving tab stop
    expect(renders.words).toBeGreaterThan(0);
    expect(renders.words).toBeLessThan(40);
    expect(renders.pages).toBe(1);
  });

  it("clears a recorded page after asking", async () => {
    const user = userEvent.setup();
    server.starts.set("2.1", keys[100] as number);
    server.updated.set(2, "2026-12-25T10:30:00Z");
    show();
    await ready(2);
    await user.click(button("Erfassung dieser Seite löschen"));
    expect(server.cleared).toHaveLength(0);
    await user.click(
      within(screen.getByRole("dialog")).getByRole("button", { name: "Seite leeren" }),
    );
    await waitFor(() => expect(server.cleared).toEqual(["?updatedAt=2026-12-25T10%3A30%3A00Z"]));
    await waitFor(() => expect(tool(/Linke Spalte/)).toHaveTextContent("geschätzt"));
  });

  it("does not overwrite a page that changed, and lets the user decide", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    const current = {
      ...pageData(2),
      updatedAt: "2026-12-25T12:00:00Z",
      lineCount: 29,
    };
    server.refuse = { status: 409, body: { code: "stale", current } };
    await user.click(save());
    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Die Seite wurde inzwischen geändert.");
    expect(alert).toHaveTextContent("29");
    expect(save()).toBeDisabled();
    expect(server.saved).toHaveLength(0);
    await user.click(button("Meine Änderungen darauf anwenden"));
    expect(screen.getByLabelText("Zeilen dieser Seite")).toHaveValue("29");
    expect(tool(/Linke Spalte/)).toHaveTextContent("B49v6w3");
    await user.click(save());
    await waitFor(() => expect(server.saved).toHaveLength(1));
    expect(server.saved[0]?.body).toMatchObject({
      updatedAt: "2026-12-25T12:00:00Z",
      lineCount: 29,
    });
  });

  it("can load the stored state instead", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    server.refuse = {
      status: 409,
      body: { code: "stale", current: { ...pageData(2), lineCount: 29 } },
    };
    await user.click(save());
    await user.click(await screen.findByRole("button", { name: "Gespeicherten Stand laden" }));
    expect(tool(/Linke Spalte/)).toHaveTextContent("geschätzt");
    expect(save()).toBeDisabled();
  });

  it.each([
    [
      { code: "columnOrder", page: 2, column: 2, otherPage: 3, otherColumn: 1 },
      "Rechte Spalte beginnt (Seite 2) passt nicht zu Seite 3, Linke Spalte beginnt",
    ],
    [{ code: "columnOrder", page: 3, column: 1 }, "Nächste Seite|lässt zu wenig Text"],
    [{ code: "firstColumn" }, "beginnt mit dem ersten Wort von 1. Mose 1,1"],
    [{ code: "column" }, "hat 2 Spalte(n)"],
    [{ code: "unknownWord", hebRefId: 49001006, position: 3 }, "Dieses Wort gibt es im Text nicht"],
    [{ code: "lineCount" }, "hat 1 bis 30 Zeilen"],
    [{ code: "emptyLines" }, "0 bis 6 leere Zeilen"],
    [
      { code: "breakDuplicate", hebRefId: 49001006, position: 3 },
      "beginnt nur einmal einen Absatz",
    ],
    [
      { code: "breakOutsidePage", hebRefId: 49001006, position: 3 },
      "„B49v6w3“ (Epheser 1,6) liegt nicht auf dieser Seite",
    ],
    [{ code: "pageOutOfRange" }, "hat die Seiten 1 bis 6"],
    [{ code: "notAllowed" }, "fehlt dir die Berechtigung"],
    [{ code: "notFound" }, "gibt es nicht (mehr)"],
    [{ code: "tooManyProposals" }, "zu viele Vorschläge"],
    [{ code: "layoutRejected" }, "wurde abgelehnt"],
  ])("explains the refusal %o", async (problem, expected) => {
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    server.refuse = { status: 400, body: problem };
    await user.click(save());
    const text = expected.split("|").pop() as string;
    expect(await screen.findByText((content) => content.includes(text))).toBeInTheDocument();
    // the clicks stay
    expect(save()).toBeEnabled();
  });

  it("sends a suggestion without a next page and stays", async () => {
    server.who = "user";
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    expect(screen.queryByRole("button", { name: "Erfassung dieser Seite löschen" })).toBeNull();
    await user.click(button("Vorschlag senden"));
    expect(await screen.findByText(/Ein Maintainer prüft ihn/)).toBeInTheDocument();
    const pending = screen.getByRole("region", { name: "Vorschlag offen" });
    expect(within(pending).getByRole("button", { name: "Vorschlag laden" })).toBeDisabled();
    expect(button("Vorschlag senden")).toBeDisabled();
    expect(router.state.location.pathname).toBe("/edit/print-layouts/3/2");
    // nothing is unsaved
    await user.click(button("Nächste Seite"));
    await ready(3);
  });

  it("leads a user on to the next page, with the start they set as left column", async () => {
    server.who = "user";
    const user = userEvent.setup();
    const confirm = vi.spyOn(window, "confirm").mockReturnValue(false);
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    await user.click(word("B49v8w5"));
    await user.click(word("B50v1w2"));
    await user.click(button("Vorschlag senden"));
    await ready(3);
    // not saved, but it stands as the left column, and the right one is next
    expect(tool(/Linke Spalte/)).toHaveTextContent("„B50v1w2“ (Philipper 1,1)");
    expect(tool(/Linke Spalte/)).not.toHaveTextContent("geschätzt");
    expect(tool(/Rechte Spalte/)).toHaveAttribute("aria-pressed", "true");
    expect(button("Vorschlag senden")).toBeDisabled();
    await user.click(word("B50v3w1"));
    await user.click(button("Vorschlag senden"));
    await waitFor(() => expect(server.saved).toHaveLength(2));
    expect(server.saved[1]?.body.columns).toEqual([
      { column: 1, hebRefId: ref(50, 1), position: 2 },
      { column: 2, hebRefId: ref(50, 3), position: 1 },
    ]);
    expect(confirm).not.toHaveBeenCalled();
  });

  it("loads the waiting suggestion, changes it and sends it again", async () => {
    server.who = "user";
    server.pending.set(2, {
      id: 4,
      createdAt: "2026-12-25T11:00:00Z",
      stale: false,
      content: {
        columns: [{ column: 1, hebRefId: ref(49, 6), position: 3 }],
        breaks: [{ hebRefId: ref(49, 7), position: 1, emptyLinesBefore: 2 }],
        lineCount: 28,
      },
    });
    const user = userEvent.setup();
    show();
    await ready(2);
    expect(tool(/Linke Spalte/)).toHaveTextContent("geschätzt");
    await user.click(button("Vorschlag laden"));
    expect(tool(/Linke Spalte/)).toHaveTextContent("B49v6w3");
    expect(screen.getByLabelText("Zeilen dieser Seite")).toHaveValue("28");
    expect(tool(/Neuer Absatz/)).toHaveTextContent("1 Absatz");
    // as sent: nothing to send again
    expect(button("Vorschlag senden")).toBeDisabled();
    await user.click(tool(/Linke Spalte/));
    await user.click(word("B49v6w4"));
    await user.click(button("Vorschlag senden"));
    await waitFor(() => expect(server.saved).toHaveLength(1));
    expect(server.saved[0]?.body).toMatchObject({
      columns: [{ column: 1, hebRefId: ref(49, 6), position: 4 }],
      lineCount: 28,
      breaks: [{ hebRefId: ref(49, 7), position: 1, emptyLinesBefore: 2 }],
    });
  });

  it("sends an outdated suggestion again unchanged", async () => {
    server.who = "user";
    server.pending.set(2, {
      id: 4,
      createdAt: "2026-12-25T11:00:00Z",
      stale: true,
      content: { columns: [{ column: 1, hebRefId: ref(49, 6), position: 3 }], breaks: [] },
    });
    const user = userEvent.setup();
    show();
    await ready(2);
    expect(screen.getByText("Die Seite wurde seit deinem Vorschlag geändert.")).toBeInTheDocument();
    await user.click(button("Vorschlag laden"));
    expect(button("Vorschlag senden")).toBeEnabled();
  });

  it("withdraws the waiting suggestion after asking", async () => {
    server.who = "user";
    server.starts.set("2.1", keys[100] as number);
    server.updated.set(2, "2026-12-25T10:30:00Z");
    const user = userEvent.setup();
    show();
    await ready(2);
    await user.click(word("B49v6w3"));
    await user.click(button("Vorschlag senden"));
    await screen.findByRole("region", { name: "Vorschlag offen" });
    await user.click(button("Vorschlag zurückziehen"));
    expect(server.saved).toHaveLength(1);
    await user.click(
      within(screen.getByRole("dialog")).getByRole("button", { name: "Vorschlag zurückziehen" }),
    );
    expect(await screen.findByText("Vorschlag zurückgezogen.")).toBeInTheDocument();
    // the page as it stands
    expect(server.saved[1]?.body).toEqual({
      updatedAt: "2026-12-25T10:30:00Z",
      columns: [{ column: 1, hebRefId: ref(49, 6), position: 1 }],
      breaks: [],
      lineCount: null,
    });
    expect(screen.queryByRole("region", { name: "Vorschlag offen" })).toBeNull();
    expect(tool(/Linke Spalte/)).toHaveTextContent("B49v6w1");
    // the choice starts anew with what is missing
    expect(tool(/Rechte Spalte/)).toHaveAttribute("aria-pressed", "true");
  });

  it("shows the maintainer's reason of the last decision", async () => {
    server.who = "user";
    const proposal = {
      printLayoutId: 3,
      printLayoutName: layout.name,
      page: 2,
      content: {},
      createdAt: "2026-12-25T11:00:00Z",
      decidedAt: "2026-12-25T12:00:00Z",
    };
    server.mine = [
      { ...proposal, id: 8, state: "superseded" },
      { ...proposal, id: 7, state: "rejected", reason: "Die rechte Spalte stimmt nicht." },
    ];
    show();
    await ready(2);
    expect(await screen.findByText(/wurde abgelehnt\./)).toBeInTheDocument();
    expect(screen.getByText("Begründung: Die rechte Spalte stimmt nicht.")).toBeInTheDocument();
  });

  it.each(["maintainer", "user"] as const)(
    "takes no clicks of a %s while a write is running",
    async (who) => {
      server.who = who;
      let release = () => {};
      server.hold = new Promise<void>((resolve) => {
        release = resolve;
      });
      const user = userEvent.setup();
      show();
      await ready(2);
      await user.click(word("B49v6w3"));
      await user.click(button(who === "user" ? "Vorschlag senden" : "Seite speichern"));
      expect(screen.getByText(/Klicks zählen erst danach/)).toBeInTheDocument();
      expect(tool(/Rechte Spalte/)).toBeDisabled();
      await user.click(word("B49v8w5"));
      await user.keyboard("{Control>}z{/Control}");
      await user.type(screen.getByLabelText("Zeilen dieser Seite"), "3");
      expect(word("B49v8w5")).toHaveAccessibleName("B49v8w5");
      expect(screen.getByLabelText("Zeilen dieser Seite")).toHaveValue("");
      release();
      await waitFor(() => expect(tool(/Rechte Spalte/)).toBeEnabled());
      // the clicked column is still there, and the next click counts
      expect(tool(/Linke Spalte/)).toHaveTextContent("B49v6w3");
      await user.click(word("B49v8w5"));
      expect(tool(/Rechte Spalte/)).toHaveTextContent("B49v8w5");
    },
  );

  it("keeps the choice and its line in one bar above the page", async () => {
    show();
    await ready(2);
    const bar = document.querySelector(".print-editor-bar") as HTMLElement;
    expect(within(bar).getByRole("group", { name: "Was der nächste Klick setzt" })).toBeVisible();
    expect(within(bar).getByText(/^Nächster Klick:/)).toBeVisible();
    // outside the grid: it stays while the whole editor scrolls
    expect(bar.parentElement).toBe(document.querySelector(".print-editor")?.parentElement);
  });

  it("asks an anonymous reader to sign in", async () => {
    server.who = "anonymous";
    show();
    expect(await screen.findByText("login page")).toBeInTheDocument();
  });

  it("drops the cached column starts after saving", async () => {
    const user = userEvent.setup();
    show();
    await ready(2);
    client.setQueryData(["printLayouts", "columns", 3, 1], { stale: true });
    await user.click(word("B49v6w3"));
    await user.click(save());
    await waitFor(() =>
      expect(client.getQueryData(["printLayouts", "columns", 3, 1])).toBeUndefined(),
    );
  });
});
