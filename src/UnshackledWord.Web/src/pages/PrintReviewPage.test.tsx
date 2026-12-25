import { QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { memo } from "react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { PageStart, PrintPageData } from "@/lib/printLayouts/page";
import type { ReviewList, ReviewPageItem } from "@/lib/printLayouts/review";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { testQueryClient } from "@/test/agentFixtures";
import { json, me } from "@/test/authHelpers";
import { PrintReviewPage } from "./PrintReviewPage";

vi.mock("@/lib/bible/bookMeasure", async () => ({
  measureBookText: (await import("@/test/fixtures/bookMeasure")).measureFromTable,
}));

const renders = vi.hoisted(() => ({ pages: 0 }));
vi.mock("@/components/BookPage", async (original) => {
  const actual = await original<typeof import("@/components/BookPage")>();
  return {
    BookPage: memo((props: Parameters<typeof actual.BookPage>[0]) => {
      renders.pages++;
      return <actual.BookPage {...props} />;
    }),
  };
});

const ref = (verse: number) => 49_001_000 + verse;
const start = (page: number, column: number, verse: number, estimated = false): PageStart => ({
  page,
  column,
  hebRefId: ref(verse),
  position: 1,
  quotedWord: `v${verse}w1`,
  estimated,
});
const books = [
  {
    id: 49,
    testament: "nt",
    nameDe: "Epheser",
    nameEn: "Ephesians",
    abbreviationDe: "Eph",
    abbreviationEn: "Eph",
    versesPerChapter: [20],
  },
];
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
  isbns: ["9783417253726"],
  recordedPages: 1,
  updatedAt: "2026-12-25T10:00:00Z",
};
const current: PrintPageData = {
  printLayoutId: 3,
  page: 2,
  columns: [start(2, 1, 3), start(2, 2, 6, true)],
  nextPage: start(3, 1, 9, true),
  breaks: [],
};
const item = (changes: Partial<ReviewPageItem> = {}): ReviewPageItem => ({
  id: 11,
  printLayoutId: 3,
  printLayoutName: layout.name,
  printLayoutState: "active",
  page: 2,
  current,
  proposed: {
    ...current,
    lineCount: 28,
    columns: [start(2, 1, 4), start(2, 2, 7)],
    nextPage: start(3, 1, 10),
    breaks: [{ hebRefId: ref(5), position: 1, emptyLinesBefore: 2, quotedWord: "v5w1" }],
  },
  content: {
    columns: [
      { column: 1, hebRefId: ref(4), position: 1 },
      { column: 2, hebRefId: ref(7), position: 1 },
    ],
    nextPage: { hebRefId: ref(10), position: 1 },
    lineCount: 28,
    breaks: [{ hebRefId: ref(5), position: 1, emptyLinesBefore: 2 }],
  },
  authorUserId: 5,
  authorDisplayName: "Leserin",
  createdAt: "2026-12-25T11:00:00Z",
  stale: false,
  ...changes,
});

const server = {
  who: "maintainer" as "anonymous" | "user" | "maintainer",
  list: { editions: [], pages: [], total: 0, page: 1, pageSize: 10 } as ReviewList,
  refuse: undefined as { status: number; body: unknown } | undefined,
  posted: [] as { path: string; body: unknown }[],
};

function stubFetch() {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = new URL(String(input), "http://localhost");
      const path = url.pathname.replace(/^\/api/, "");
      if (path === "/auth/me") {
        return server.who === "anonymous"
          ? new Response("", { status: 401 })
          : json({ ...me, roles: server.who === "maintainer" ? ["user", "maintainer"] : ["user"] });
      }
      if (path === "/meta-bible/structure") return json({ books });
      if (path === "/printLayouts/3") return json(layout);
      if (path === "/elberfelder/bookText/49") {
        return json({
          bibleBookId: 49,
          verses: Array.from({ length: 20 }, (_, v) => ({
            hebRefId: ref(v + 1),
            chapter: 1,
            verse: v + 1,
            words: Array.from({ length: 10 }, (_, i) => `v${v + 1}w${i + 1}`),
          })),
        });
      }
      if (path === "/maintainer/print-layout-proposals") return json(server.list);
      if (init?.method === "POST") {
        server.posted.push({
          path: path.replace("/maintainer/print-layout-proposals/", ""),
          body: JSON.parse((init.body as string | undefined) ?? "null"),
        });
        if (server.refuse) {
          const { status, body } = server.refuse;
          server.refuse = undefined;
          return json(body, status);
        }
        server.list = { ...server.list, editions: [], pages: [], total: 0 };
        return json({});
      }
      return new Response("{}", { status: 404 });
    }),
  );
}

let client: ReturnType<typeof testQueryClient>;

function show() {
  const router = createMemoryRouter(
    [
      { path: "/edit/print-layouts", element: <PrintReviewPage /> },
      { path: "/login", element: <p>login page</p> },
    ],
    { initialEntries: ["/edit/print-layouts"] },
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

const withPages = (...pages: ReviewPageItem[]) => {
  server.list = { ...server.list, pages, total: pages.length };
};
const button = (name: string) => screen.getByRole("button", { name });
const compared = () => screen.findByRole("region", { name: "Vorgeschlagen" });

beforeEach(async () => {
  localStorage.clear();
  await i18n.changeLanguage("de");
  server.who = "maintainer";
  server.list = { editions: [], pages: [], total: 0, page: 1, pageSize: 10 };
  server.refuse = undefined;
  server.posted.length = 0;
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

describe("review of print suggestions", () => {
  it("is for maintainers only", async () => {
    server.who = "user";
    show();
    expect(await screen.findByRole("alert")).toBeInTheDocument();
  });

  it("sends anonymous visitors to the sign-in", async () => {
    server.who = "anonymous";
    show();
    expect(await screen.findByText("login page")).toBeInTheDocument();
  });

  it("shows both pages, the changed starts in words, author and time", async () => {
    withPages(item());
    show();
    await compared();
    expect(screen.getByRole("region", { name: "Bisher" })).toHaveTextContent("v3w1");
    expect(screen.getByRole("region", { name: "Vorgeschlagen" })).not.toHaveTextContent("v3w1");
    for (const line of [
      "Linke Spalte beginnt: „v4w1“ (Epheser 1,4), bisher „v3w1“ (Epheser 1,3)",
      "Rechte Spalte beginnt: „v7w1“ (Epheser 1,7), bisher geschätzt „v6w1“ (Epheser 1,6)",
      "Nächste Seite beginnt: „v10w1“ (Epheser 1,10), bisher geschätzt „v9w1“ (Epheser 1,9)",
      "Zeilen dieser Seite: 28, bisher volle Seite",
      "Neuer Absatz bei „v5w1“ (Epheser 1,5), leere Zeilen davor: 2",
    ]) {
      expect(screen.getByText(line)).toBeInTheDocument();
    }
    expect(screen.getByText("von Leserin")).toBeInTheDocument();
    expect(screen.getByText(/25\.12\.26/)).toBeInTheDocument();
  });

  it("accepts a suggestion and refreshes what was cached", async () => {
    const user = userEvent.setup();
    withPages(item());
    show();
    await compared();
    client.setQueryData(["printLayouts", "columns", 3, 1], { old: true });
    client.setQueryData(["printLayouts", "list", 1], []);
    await user.click(button("Annehmen"));
    expect(await screen.findByText("Vorschlag angenommen.")).toBeInTheDocument();
    expect(server.posted).toEqual([{ path: "11/accept", body: {} }]);
    expect(client.getQueryData(["printLayouts", "columns", 3, 1])).toBeUndefined();
    expect(client.getQueryState(["printLayouts", "list", 1])?.isInvalidated).toBe(true);
    expect(await screen.findByText("Kein Vorschlag wartet auf Prüfung.")).toBeInTheDocument();
  });

  it("applies a stale suggestion only after a second step", async () => {
    const user = userEvent.setup();
    withPages(item({ stale: true }));
    show();
    await compared();
    expect(screen.getByText("Die Seite wurde seit dem Vorschlag geändert.")).toBeInTheDocument();
    await user.click(button("Annehmen"));
    expect(server.posted).toHaveLength(0);
    await user.click(button("Trotzdem annehmen"));
    await waitFor(() =>
      expect(server.posted).toEqual([{ path: "11/accept", body: { force: true } }]),
    );
  });

  it("rejects with a reason", async () => {
    const user = userEvent.setup();
    withPages(item());
    show();
    await compared();
    await user.click(button("Ablehnen"));
    const dialog = screen.getByRole("dialog");
    renders.pages = 0;
    await user.type(within(dialog).getByRole("textbox"), "  Falsche Spalte ");
    // typing a reason renders no page again
    expect(renders.pages).toBe(0);
    await user.click(within(dialog).getByRole("button", { name: "Ablehnen" }));
    expect(await screen.findByText("Vorschlag abgelehnt.")).toBeInTheDocument();
    expect(server.posted).toEqual([{ path: "11/reject", body: { reason: "Falsche Spalte" } }]);
  });

  it("accepts and rejects proposed editions", async () => {
    const user = userEvent.setup();
    server.list = {
      ...server.list,
      editions: [{ printLayout: { ...layout, state: "proposed" }, authorDisplayName: "Leserin" }],
    };
    show();
    const editions = await screen.findByRole("region", { name: "Neue Ausgaben" });
    expect(editions).toHaveTextContent("9783417253726");
    await user.click(within(editions).getByRole("button", { name: "Annehmen" }));
    await waitFor(() => expect(server.posted).toEqual([{ path: "editions/3/accept", body: {} }]));
  });

  it("rejects a proposed edition", async () => {
    const user = userEvent.setup();
    server.list = {
      ...server.list,
      editions: [{ printLayout: { ...layout, state: "proposed" } }],
    };
    show();
    await user.click(await screen.findByRole("button", { name: "Ablehnen" }));
    const dialog = screen.getByRole("dialog");
    expect(dialog).toHaveTextContent("Die ISBN der Ausgabe werden wieder frei");
    await user.click(within(dialog).getByRole("button", { name: "Ablehnen" }));
    await waitFor(() => expect(server.posted).toEqual([{ path: "editions/3/reject", body: {} }]));
  });

  it("does not offer to accept a page of an edition that waits", async () => {
    withPages(item({ printLayoutState: "proposed" }));
    show();
    await compared();
    expect(button("Annehmen")).toBeDisabled();
    expect(screen.getByText(/Nimm zuerst die Ausgabe an/)).toBeInTheDocument();
  });

  it("names the problem of a suggestion that no longer passes", async () => {
    withPages(item({ proposed: undefined, problem: { code: "columnOrder", page: 2, column: 2 } }));
    show();
    expect(
      await screen.findByText(/Rechte Spalte beginnt \(Seite 2\) lässt zu wenig Text/),
    ).toBeInTheDocument();
    expect(screen.getByRole("region", { name: "Bisher" })).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Vorgeschlagen" })).toBeNull();
    expect(button("Annehmen")).toBeDisabled();
  });

  it.each([
    ["de", "stale", "Die Seite wurde inzwischen geändert. Nichts wurde übernommen."],
    ["de", "notPending", "Über diesen Vorschlag wurde schon entschieden."],
    ["de", "layoutNotAccepted", "Die Ausgabe ist noch nicht angenommen."],
    ["de", "layoutRejected", "Die Ausgabe wurde abgelehnt"],
    ["de", "reason", "Der Grund darf höchstens 500 Zeichen haben."],
    ["de", "notFound", "Diesen Vorschlag gibt es nicht (mehr)."],
    ["en", "stale", "The page was changed in the meantime. Nothing was applied."],
    ["en", "notPending", "This suggestion has been decided already."],
    ["en", "layoutNotAccepted", "The edition is not accepted yet."],
    ["en", "layoutRejected", "The edition was rejected"],
    ["en", "reason", "The reason may have at most 500 characters."],
    ["en", "notFound", "This suggestion does not exist (any more)."],
  ])("explains in %s the refusal %s", async (language, code, message) => {
    await i18n.changeLanguage(language);
    const user = userEvent.setup();
    withPages(item());
    show();
    const proposed = language === "de" ? "Vorgeschlagen" : "Suggested";
    await screen.findByRole("region", { name: proposed });
    server.refuse = { status: 409, body: { code } };
    await user.click(button(language === "de" ? "Annehmen" : "Accept"));
    expect(await screen.findByText((text) => text.includes(message))).toBeInTheDocument();
  });
});
