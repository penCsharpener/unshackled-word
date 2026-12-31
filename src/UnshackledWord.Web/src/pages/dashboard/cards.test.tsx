import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider, useLocation } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { Note } from "@/lib/notes/api";
import type { PassOverview, ReadingPass } from "@/lib/reading/api";
import type { VocabCourse } from "@/lib/vocab/api";
import { json, me } from "@/test/authHelpers";
import { fixtureBooks } from "@/test/fixtures/bibleStructure";
import { BiblePage } from "../BiblePage";

const john = {
  id: 43,
  testament: "nt",
  nameDe: "Johannes",
  nameEn: "John",
  abbreviationDe: "Joh",
  abbreviationEn: "John",
  versesPerChapter: [51, 25, 36, 54, 47],
};

const pass = (overrides: Partial<ReadingPass> = {}): ReadingPass => ({
  id: 7,
  name: "Durchgang 1",
  isActive: true,
  startedAt: "2026-12-01T10:00:00Z",
  readVerses: 0,
  totalVerses: 0,
  ...overrides,
});

/** Overview with the books given as `[bookId, [read, total] per chapter]`. */
function overview(
  books: [number, [number, number][]][],
  last?: [number, number],
  scale: Partial<PassOverview> = {},
): PassOverview {
  const list = books.map(([bookId, chapters]) => ({
    bookId,
    read: chapters.reduce((sum, [read]) => sum + read, 0),
    total: chapters.reduce((sum, [, total]) => sum + total, 0),
    chapters: chapters.map(([read, total], i) => ({ chapter: i + 1, read, total })),
  }));
  return {
    passId: 7,
    name: "Durchgang 1",
    read: list.reduce((sum, book) => sum + book.read, 0),
    total: list.reduce((sum, book) => sum + book.total, 0),
    lastChapter: last && { bookId: last[0], chapter: last[1] },
    books: list,
    ...scale,
  };
}

const JOHN_4_DONE = overview(
  [
    [1, [[31, 31]]],
    [
      43,
      [
        [0, 51],
        [0, 25],
        [0, 36],
        [54, 54],
        [0, 47],
      ],
    ],
  ],
  [43, 4],
);

const greek: VocabCourse = {
  code: "nt-greek",
  track: "G",
  nameDe: "Neues Testament (Griechisch)",
  nameEn: "New Testament (Greek)",
  totalEntries: 5000,
  totalOccurrences: 138000,
  known: 0,
  due: 0,
  newAvailable: 5000,
  coverage: 0,
};
const hebrew: VocabCourse = { ...greek, code: "ot-hebrew", track: "H" };

const note = (id: string, verse: number, bodyLinked: string) =>
  ({
    id,
    anchor: {
      kind: "verse",
      bookId: 43,
      chapter: 4,
      startHebRefId: 43004000 + verse,
      startVerse: verse,
    },
    anchorState: "ok",
    bodyMarkdown: bodyLinked,
    bodyLinked,
    visibility: "private",
    publicState: "none",
    isOwn: true,
    createdAt: "2026-12-22T10:00:00Z",
  }) as Note;

type Answer = unknown | "error" | "pending";
interface Server {
  signedIn: boolean;
  userId: number;
  passes: Answer;
  overview: Answer;
  chapter: Answer;
  courses: Answer;
  notes: Answer;
  structure: Answer;
  requests: string[];
}

const newServer = (overrides: Partial<Server> = {}): Server => ({
  signedIn: true,
  userId: 1,
  passes: { passes: [] },
  overview: undefined,
  chapter: { passId: 7, verses: [] },
  courses: { courses: [greek, hebrew] },
  notes: { total: 0, notes: [] },
  structure: { books: [...fixtureBooks, john] },
  requests: [],
  ...overrides,
});

function Where() {
  const { pathname, hash } = useLocation();
  return <p data-testid="where">{pathname + hash}</p>;
}

function renderPage(server: Server) {
  const answer = (value: Answer) => {
    if (value === "pending") return new Promise<Response>(() => {});
    return Promise.resolve(value === "error" ? new Response("", { status: 500 }) : json(value));
  };
  vi.stubGlobal(
    "fetch",
    vi.fn((input: RequestInfo | URL) => {
      const url = String(input).replace(/^.*\/api/, "");
      server.requests.push(url);
      if (url === "/auth/me")
        return server.signedIn
          ? answer({ ...me, userId: server.userId, roles: ["user"] })
          : Promise.resolve(new Response("", { status: 401 }));
      if (url === "/reading/passes") return answer(server.passes);
      if (url === "/reading/passes/7/overview") return answer(server.overview);
      if (url.startsWith("/reading/chapter/")) return answer(server.chapter);
      if (url === "/vocab/courses") return answer(server.courses);
      if (url.startsWith("/notes/mine")) return answer(server.notes);
      if (url.includes("/meta-bible/structure")) return answer(server.structure);
      return Promise.resolve(new Response("", { status: 404 }));
    }),
  );
  const router = createMemoryRouter(
    [
      { path: "/bible", element: <BiblePage /> },
      { path: "*", element: <Where /> },
    ],
    { initialEntries: ["/bible"] },
  );
  const client = new QueryClient({
    // the stale time of the app: a card must not show old numbers because of it
    defaultOptions: { queries: { retry: false, staleTime: 5 * 60 * 1000 } },
  });
  render(
    <QueryClientProvider client={client}>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  return { router, client };
}

const card = (name: string | RegExp) => screen.findByRole("region", { name });
/** The card once it is loaded, with plain spaces instead of the ones in numbers. */
async function loaded(name: string | RegExp) {
  await waitFor(async () => expect(await card(name)).toHaveAttribute("aria-busy", "false"));
  return card(name);
}
const text = (element: HTMLElement) => (element.textContent ?? "").replace(/\s/g, " ");
const pickerLink = () => screen.findByRole("link", { name: "1. Mose 1" });

beforeEach(() => i18n.changeLanguage("de").then(() => undefined));
afterEach(() => vi.unstubAllGlobals());

describe("dashboard cards", () => {
  it("ask nothing personal for an anonymous visitor", async () => {
    const server = newServer({ signedIn: false });
    renderPage(server);
    await pickerLink();
    await screen.findByRole("link", { name: "Anmelden" });
    expect(
      screen.queryByRole("region", { name: /Vokabeln|Lesefortschritt|Weiterlesen/ }),
    ).toBeNull();
    expect(server.requests.filter((url) => /reading|vocab|notes/.test(url))).toEqual([]);
  });

  it("explain the first step to a new account, without zeros and without a notes card", async () => {
    renderPage(newServer());
    const reading = await loaded("Lesefortschritt");
    expect(text(reading)).toContain("Noch nichts abgehakt");
    expect(within(reading).getByRole("link", { name: "Mit Johannes 1 beginnen" })).toHaveAttribute(
      "href",
      "/bible/43/1",
    );
    const vocab = await loaded("Vokabeln");
    expect(within(vocab).getByRole("link", { name: "Kurs wählen" })).toHaveAttribute(
      "href",
      "/learn",
    );
    expect(text(reading) + text(vocab)).not.toContain("0");
    await waitFor(() => expect(screen.queryByRole("region", { name: "Meine Notizen" })).toBeNull());
  });

  it("keep their frames while loading; picker and links do not wait", async () => {
    renderPage(newServer({ passes: "pending", courses: "pending", notes: "pending" }));
    await pickerLink();
    for (const name of ["Weiterlesen", "Vokabeln", "Meine Notizen"]) {
      expect(await card(name)).toHaveAttribute("aria-busy", "true");
    }
    expect(screen.getByRole("link", { name: "Grammatik" })).toBeInTheDocument();
  });

  it("leave the others usable when one fails, and load again on request", async () => {
    const server = newServer({
      courses: "error",
      passes: { passes: [pass()] },
      overview: JOHN_4_DONE,
      notes: { total: 1, notes: [note("a", 24, "Geist")] },
    });
    renderPage(server);
    const vocab = await card("Vokabeln");
    expect(await within(vocab).findByRole("alert")).toBeInTheDocument();
    expect(text(await loaded(/^Weiterlesen/))).toContain("Johannes 5");
    expect(text(await loaded("Meine Notizen"))).toContain("Geist");
    await pickerLink();
    expect(screen.getAllByRole("alert")).toHaveLength(1);

    server.courses = { courses: [{ ...greek, due: 2, known: 1 }] };
    await userEvent.click(within(vocab).getByRole("button", { name: "Erneut versuchen" }));
    expect(await within(vocab).findByText("2 Karten fällig")).toBeInTheDocument();
  });

  it("work with data in only one of the two upper cards", async () => {
    renderPage(newServer({ courses: { courses: [{ ...greek, due: 1, known: 0 }, hebrew] } }));
    expect(text(await loaded("Vokabeln"))).toContain("1 Karte fällig");
    expect(text(await loaded("Lesefortschritt"))).toContain("Noch nichts abgehakt");
  });
});

describe("ContinueReadingCard", () => {
  it("leads from the completed John 4 to John 5", async () => {
    renderPage(newServer({ passes: { passes: [pass()] }, overview: JOHN_4_DONE }));
    const reading = await loaded("Weiterlesen · Durchgang 1");
    expect(within(reading).getByText("Johannes 5")).toBeInTheDocument();
    expect(text(reading)).toContain("85 von 244 Versen (34,8 %)");
    expect(text(reading)).toContain("1 Buch fertig");
    await userEvent.click(within(reading).getByRole("button", { name: "Weiterlesen" }));
    expect((await screen.findByTestId("where")).textContent).toBe("/bible/43/5");
  });

  it("opens a started chapter at its first unread verse", async () => {
    renderPage(
      newServer({
        passes: { passes: [pass()] },
        overview: overview([[43, [[2, 51]]]], [43, 1]),
        chapter: { passId: 7, verses: [1, 2] },
      }),
    );
    const reading = await loaded(/^Weiterlesen/);
    expect(text(reading)).not.toContain("fertig");
    await userEvent.click(within(reading).getByRole("button", { name: "Weiterlesen" }));
    expect((await screen.findByTestId("where")).textContent).toBe("/bible/43/1#v3");
  });

  it("says so when the chapter could not be opened", async () => {
    renderPage(
      newServer({
        passes: { passes: [pass()] },
        overview: overview([[43, [[2, 51]]]], [43, 1]),
        chapter: "error",
      }),
    );
    const reading = await loaded(/^Weiterlesen/);
    await userEvent.click(within(reading).getByRole("button", { name: "Weiterlesen" }));
    expect(await within(reading).findByRole("alert")).toHaveTextContent("Lesestelle");
    expect(within(reading).getByRole("button", { name: "Weiterlesen" })).toBeEnabled();
  });

  it("writes numbers in the language of the interface", async () => {
    await i18n.changeLanguage("en");
    renderPage(
      newServer({
        passes: { passes: [pass()] },
        overview: { ...JOHN_4_DONE, read: 7480, total: 31169 },
      }),
    );
    expect(text(await loaded(/^Continue reading/))).toContain("7,480 of 31,169 verses (23.9%)");
    await act(() => i18n.changeLanguage("de"));
    expect(text(await loaded(/^Weiterlesen/))).toContain("7.480 von 31.169 Versen (23,9 %)");
  });

  it("links a completely read Bible to the page of the read-through", async () => {
    renderPage(
      newServer({ passes: { passes: [pass()] }, overview: overview([[43, [[51, 51]]]], [43, 1]) }),
    );
    const reading = await loaded(/^Weiterlesen/);
    expect(within(reading).getByText("Alles gelesen")).toBeInTheDocument();
    expect(within(reading).getByRole("link", { name: "Durchgang abschließen" })).toHaveAttribute(
      "href",
      "/reading",
    );
  });

  it("starts an active read-through without ticks, without zeros", async () => {
    renderPage(
      newServer({
        passes: { passes: [pass({ name: "Neu" })] },
        overview: overview([[1, [[0, 31]]]]),
      }),
    );
    const reading = await loaded("Weiterlesen · Neu");
    expect(text(reading)).toContain("Noch nichts abgehakt");
    expect(text(reading)).not.toContain("0");
    await userEvent.click(within(reading).getByRole("button", { name: "Mit 1. Mose 1 beginnen" }));
    expect((await screen.findByTestId("where")).textContent).toBe("/bible/1/1");
  });

  it("points to the read-throughs when none is active", async () => {
    renderPage(
      newServer({
        passes: { passes: [pass({ isActive: false, finishedAt: "2026-12-20T10:00:00Z" })] },
      }),
    );
    const reading = await loaded("Lesefortschritt");
    expect(text(reading)).toContain("Kein aktiver Durchgang");
    expect(text(reading)).toContain("1 Durchgang abgeschlossen");
    expect(within(reading).getByRole("link", { name: "Durchgang wählen" })).toHaveAttribute(
      "href",
      "/reading",
    );
  });

  it("stays usable without the book names", async () => {
    renderPage(
      newServer({ passes: { passes: [pass()] }, overview: JOHN_4_DONE, structure: "error" }),
    );
    const reading = await loaded(/^Weiterlesen/);
    expect(within(reading).getByText("Nächstes Kapitel")).toBeInTheDocument();
    expect(within(reading).getByRole("button", { name: "Weiterlesen" })).toBeEnabled();
  });

  it("loads the overview again after its error", async () => {
    const server = newServer({ passes: { passes: [pass()] }, overview: "error" });
    renderPage(server);
    const reading = await card("Weiterlesen");
    await within(reading).findByRole("alert");
    server.overview = JOHN_4_DONE;
    await userEvent.click(within(reading).getByRole("button", { name: "Erneut versuchen" }));
    expect(await screen.findByText("Johannes 5")).toBeInTheDocument();
  });
});

describe("VocabCard", () => {
  it("adds up the due cards and shows a line per started course", async () => {
    renderPage(
      newServer({
        courses: {
          courses: [
            { ...greek, due: 1018, known: 1212, coverage: 61.3 },
            { ...hebrew, due: 6, known: 1, coverage: 2 },
          ],
        },
      }),
    );
    const vocab = text(await loaded("Vokabeln"));
    expect(vocab).toContain("1.024 Karten fällig");
    expect(vocab).toContain("Griechisch: 1.018 fällig, 1.212 Wörter bekannt, 61,3 % des Textes");
    expect(vocab).toContain("Hebräisch und Aramäisch: 6 fällig, 1 Wort bekannt, 2 % des Textes");
  });

  it("says that nothing is due and leaves out a course that was not started", async () => {
    renderPage(newServer({ courses: { courses: [{ ...greek, known: 5, coverage: 20 }, hebrew] } }));
    const vocab = await loaded("Vokabeln");
    expect(text(vocab)).toContain("Keine Karten fällig");
    expect(text(vocab)).not.toContain("Hebräisch");
    expect(within(vocab).getByRole("link", { name: "Lernen" })).toHaveAttribute("href", "/learn");
  });
});

describe("NotesCard", () => {
  it("shows the total and the first line of the newest notes as plain text", async () => {
    const server = newServer({
      notes: {
        total: 1037,
        notes: [
          note(
            "a",
            24,
            "\n---\n## **Geist** ohne Artikel, vgl. [2. Kor 3,17](/bible/47/3)\n\nMehr",
          ),
          note("b", 25, "Kurz"),
        ],
      },
    });
    renderPage(server);
    const notes = await loaded("Meine Notizen");
    expect(within(notes).getByText("1.037 Notizen")).toBeInTheDocument();
    expect(within(notes).getByRole("link", { name: "Johannes 4,24" })).toHaveAttribute(
      "href",
      "/bible/43/4?v=24&note=a#v24",
    );
    expect(within(notes).getByText("Geist ohne Artikel, vgl. 2. Kor 3,17")).toBeInTheDocument();
    expect(within(notes).getByRole("link", { name: "Alle Notizen" })).toHaveAttribute(
      "href",
      "/notes",
    );
    expect(server.requests).toContain("/notes/mine?skip=0&take=3");
  });
});

describe("return to the dashboard", () => {
  it("shows new numbers, although the cache of the app is still fresh", async () => {
    const server = newServer({
      passes: { passes: [pass()] },
      overview: overview([[43, [[2, 51]]]], [43, 1]),
      courses: { courses: [{ ...greek, due: 3 }] },
    });
    const { router } = renderPage(server);
    await screen.findByText("Johannes 1");
    await screen.findByText("3 Karten fällig");
    await act(() => router.navigate("/reading"));
    server.overview = JOHN_4_DONE;
    server.courses = { courses: [{ ...greek, due: 2, known: 1 }] };
    server.notes = { total: 1, notes: [note("a", 24, "Neu")] };
    await act(() => router.navigate("/bible"));
    expect(await screen.findByText("Johannes 5")).toBeInTheDocument();
    expect(await screen.findByText("2 Karten fällig")).toBeInTheDocument();
    expect(await screen.findByText("1 Notiz")).toBeInTheDocument();
  });

  it("keeps the personal answers of two accounts apart", async () => {
    const server = newServer({ userId: 5, passes: { passes: [pass()] }, overview: JOHN_4_DONE });
    const { client } = renderPage(server);
    await screen.findByText("Johannes 5");
    await loaded("Vokabeln");
    const keys = client
      .getQueryCache()
      .getAll()
      .map((query) => query.queryKey)
      .filter(([area]) => ["reading", "vocab", "notes"].includes(String(area)));
    expect(new Set(keys.map(([area]) => area))).toEqual(new Set(["reading", "vocab", "notes"]));
    for (const key of keys) expect(key).toContain(5);
  });
});
