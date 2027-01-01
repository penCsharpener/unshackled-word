import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider, useLocation } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { BookChapterPickerProps } from "@/components/BookChapterPicker";
import type { DashboardCardProps } from "@/components/DashboardCard";
import type { NavCardProps } from "@/components/NavCard";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { Activity } from "@/lib/dashboard/activity";
import type { Note } from "@/lib/notes/api";
import type { PassOverview, ReadingPass } from "@/lib/reading/api";
import { setCountSkippedDays } from "@/lib/readings/skippedDays";
import type { ReadingNumbers } from "@/lib/readings/types";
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

/** 28 days up to 10 March 2026 with the given numbers `[verses, reviews]` on the last ones. */
function activity(
  last: [number, number][],
  streaks: [current: number, longest: number],
  pace?: Activity["pace"],
): Activity {
  const days = Array.from({ length: 28 }, (_, i) => {
    const [verses, reviews] = last[i - 28 + last.length] ?? [0, 0];
    // 11 February is the first of the 28 days
    const [month, day] = i < 18 ? ["02", i + 11] : ["03", i - 17];
    return { date: `2026-${month}-${String(day).padStart(2, "0")}`, verses, reviews };
  });
  return {
    today: "2026-03-10",
    days,
    currentStreak: streaks[0],
    longestStreak: streaks[1],
    ...(pace && { pace }),
  };
}
const NO_ACTIVITY = activity([], [0, 0]);
const PACE = { versesPerDay: 44, finishMonth: "2028-02" };

type Answer = unknown | "error" | "pending";
interface Server {
  signedIn: boolean;
  userId: number;
  passes: Answer;
  overview: Answer;
  chapter: Answer;
  courses: Answer;
  notes: Answer;
  activity: Answer;
  readings: Answer;
  goals: Answer;
  /** Time zones the server does not know. */
  unknownZones: string[];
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
  activity: NO_ACTIVITY,
  readings: { readings: [] },
  goals: { goals: [] },
  unknownZones: [],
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
      if (url.startsWith("/book-readings?state=open&")) return answer(server.readings);
      if (url.startsWith("/study-goals?state=open&")) return answer(server.goals);
      if (url.startsWith("/notes/mine")) return answer(server.notes);
      if (url.startsWith("/dashboard/activity")) {
        const zone = new URL(url, "http://localhost").searchParams.get("timeZone") ?? "";
        return server.unknownZones.includes(zone)
          ? Promise.resolve(new Response("", { status: 400 }))
          : answer(server.activity);
      }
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

const numbers = (changes: Partial<ReadingNumbers> = {}): ReadingNumbers => ({
  pagesTotal: 200,
  pagesRead: 30,
  pagesRemaining: 170,
  readingDays: 4,
  ...changes,
});

const openBook = (id: number, title: string, changes: Partial<ReadingNumbers> = {}) => ({
  id,
  state: "open",
  fromPage: 1,
  toPage: 200,
  createdAt: "2026-12-01T10:00:00Z",
  book: { id: id + 10, title, authors: [], firstPage: 1, lastPage: 200 },
  numbers: numbers(changes),
});

const goal = (id: number, name: string, changes: Partial<ReadingNumbers> = {}) => ({
  id,
  name,
  dueDate: "2027-03-01",
  state: "open",
  createdAt: "2026-12-01T10:00:00Z",
  numbers: numbers(changes),
  readings: [],
});

/** What rendered, in order: the heading of a card frame, "picker", or "link" for a link card. */
const rendered = vi.hoisted(() => ({ cards: [] as string[] }));
vi.mock("@/components/BookChapterPicker", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/BookChapterPicker")>();
  return {
    ...actual,
    BookChapterPicker: (props: BookChapterPickerProps) => {
      rendered.cards.push("picker");
      return <actual.BookChapterPicker {...props} />;
    },
  };
});
vi.mock("@/components/NavCard", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/NavCard")>();
  return {
    NavCard: (props: NavCardProps) => {
      rendered.cards.push("link");
      return <actual.NavCard {...props} />;
    },
  };
});
vi.mock("@/components/DashboardCard", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/DashboardCard")>();
  return {
    DashboardCard: (props: DashboardCardProps) => {
      rendered.cards.push(props.heading);
      return <actual.DashboardCard {...props} />;
    },
  };
});

beforeEach(() => i18n.changeLanguage("de").then(() => undefined));
beforeEach(() => {
  rendered.cards = [];
});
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
    expect(
      server.requests.filter((url) => /reading|vocab|notes|activity|study-goals/.test(url)),
    ).toEqual([]);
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
    const server = newServer({
      userId: 5,
      passes: { passes: [pass()] },
      overview: JOHN_4_DONE,
      readings: { readings: [openBook(1, "Institutio")] },
    });
    const { client } = renderPage(server);
    await screen.findByText("Johannes 5");
    await loaded("Vokabeln");
    const keys = client
      .getQueryCache()
      .getAll()
      .map((query) => query.queryKey)
      .filter(([area]) =>
        ["reading", "readings", "vocab", "notes", "dashboard"].includes(String(area)),
      );
    expect(new Set(keys.map(([area]) => area))).toEqual(
      new Set(["reading", "readings", "vocab", "notes", "dashboard"]),
    );
    for (const key of keys) expect(key).toContain(5);
  });
});

describe("renders of the page", () => {
  it.each<[string, string[], Partial<Server>, string]>([
    [
      "Weiterlesen",
      ["reading"],
      { overview: overview([[43, [[3, 51]]]], [43, 1]) },
      "Weiterlesen · Durchgang 1",
    ],
    ["Vokabeln", ["vocab"], { courses: { courses: [{ ...greek, due: 2 }] } }, "Vokabeln"],
    [
      "Meine Notizen",
      ["notes"],
      { notes: { total: 2, notes: [note("b", 25, "Neu")] } },
      "Meine Notizen",
    ],
    ["Serie", ["dashboard"], { activity: activity([[5, 0]], [2, 2]) }, "Serie"],
    [
      "Meine Bücher",
      ["readings", "list"],
      { readings: { readings: [openBook(1, "Institutio", { pagesRead: 40 })] } },
      "Meine Bücher",
    ],
    [
      "Studienziel",
      ["readings", "goals"],
      { goals: { goals: [goal(3, "Examen", { pagesRead: 60 })] } },
      "Studienziel bis 1. März 2027",
    ],
  ])(
    "the answer of %s renders neither another card nor the picker nor the links",
    async (_, queryKey, answer, heading) => {
      const server = newServer({
        passes: { passes: [pass()] },
        overview: JOHN_4_DONE,
        courses: { courses: [{ ...greek, due: 3 }] },
        notes: { total: 1, notes: [note("a", 24, "Geist")] },
        activity: activity([[5, 0]], [1, 2]),
        readings: { readings: [openBook(1, "Institutio")] },
        goals: { goals: [goal(3, "Examen")] },
      });
      const { client } = renderPage(server);
      await pickerLink();
      await waitFor(() => expect(client.isFetching()).toBe(0));
      await loaded("Letzte 4 Wochen");
      expect(new Set(rendered.cards)).toEqual(
        new Set([
          "picker",
          "link",
          "Weiterlesen",
          "Weiterlesen · Durchgang 1",
          "Vokabeln",
          "Serie",
          "Letzte 4 Wochen",
          "Meine Notizen",
          "Meine Bücher",
          "Studienziel bis 1. März 2027",
        ]),
      );

      Object.assign(server, answer);
      rendered.cards = [];
      await act(async () => {
        await client.refetchQueries({ queryKey });
        // the query tells its card one tick after the answer
        await new Promise((resolve) => setTimeout(resolve, 20));
      });
      expect(new Set(rendered.cards)).toEqual(new Set([heading]));
    },
  );
});

describe("activity", () => {
  const ZONE = Intl.DateTimeFormat().resolvedOptions().timeZone;
  const activityRequests = (server: Server) =>
    server.requests.filter((url) => url.startsWith("/dashboard/activity"));
  const ACTIVE = activity(
    [
      [1024, 0],
      [0, 0],
      [36, 1],
    ],
    [1, 19],
    PACE,
  );
  const reader = (overrides: Partial<Server> = {}) =>
    newServer({
      passes: { passes: [pass()] },
      overview: JOHN_4_DONE,
      activity: ACTIVE,
      ...overrides,
    });

  it("is asked for once, in the time zone of the browser, for all three places", async () => {
    const server = reader();
    renderPage(server);
    expect(text(await loaded("Serie"))).toContain("1 Tag in Folge");
    expect(text(await loaded("Serie"))).toContain("Längste Serie: 19 Tage");
    expect(text(await loaded("Serie"))).toContain("Heute: 36 Verse gelesen, 1 Karte wiederholt");
    expect(text(await loaded("Letzte 4 Wochen"))).toContain("An 2 von 28 Tagen aktiv");
    expect(text(await loaded(/^Weiterlesen/))).toContain("Bei diesem Tempo fertig im Februar 2028");
    expect(activityRequests(server)).toEqual([
      `/dashboard/activity?timeZone=${encodeURIComponent(ZONE)}`,
    ]);
  });

  it("shows totals, bars that can be read by keyboard, and the same days as a table", async () => {
    renderPage(reader());
    const weeks = await loaded("Letzte 4 Wochen");
    expect(text(weeks)).toContain("1.060 Verse gelesen");
    expect(text(weeks)).toContain("1 Karte wiederholt");

    const verses = within(weeks).getByRole("slider", { name: "Verse je Tag" });
    const cards = within(weeks).getByRole("slider", { name: "Karten je Tag" });
    expect(verses).toHaveAttribute("aria-valuetext", "10. März: 36 Verse");
    expect(cards).toHaveAttribute("aria-valuetext", "10. März: 1 Karte");
    // each row has its own scale
    expect(cards.querySelector("rect")).toHaveAttribute("height", "100%");
    act(() => verses.focus());
    await userEvent.keyboard("{Home}");
    expect(verses).toHaveAttribute("aria-valuetext", "11. Feb.: 0 Verse");

    const rows = within(weeks).getAllByRole("row", { hidden: true });
    expect(rows).toHaveLength(29);
    expect(rows[1]).toHaveTextContent("11. Feb.00");
    expect(rows[26]).toHaveTextContent("8. März1.0240");
    expect(rows[28]).toHaveTextContent("10. März361");
  });

  it("speaks English", async () => {
    await i18n.changeLanguage("en");
    renderPage(reader());
    expect(text(await loaded("Streak"))).toContain("Today: 36 verses read, 1 card reviewed");
    expect(text(await loaded("Last 4 weeks"))).toContain("Active on 2 of 28 days");
    expect(text(await loaded(/^Continue reading/))).toContain(
      "At this pace you finish in February 2028",
    );
  });

  it("keeps a running streak on a day without activity yet", async () => {
    renderPage(
      reader({
        activity: activity(
          [
            [5, 0],
            [0, 0],
          ],
          [9, 9],
        ),
      }),
    );
    const streak = text(await loaded("Serie"));
    expect(streak).toContain("9 Tage in Folge");
    expect(streak).toContain("Heute: noch nichts");
    expect(text(await loaded(/^Weiterlesen/))).not.toContain("Tempo");
  });

  it("reads neutrally after a streak has ended", async () => {
    renderPage(
      reader({
        activity: activity(
          [
            [5, 0],
            [0, 0],
            [0, 0],
          ],
          [0, 4],
        ),
      }),
    );
    const streak = text(await loaded("Serie"));
    expect(streak).toContain("Heute noch nichts");
    expect(streak).toContain("Längste Serie: 4 Tage");
    expect(streak).not.toContain("0");
    expect(await card("Letzte 4 Wochen")).toBeInTheDocument();
  });

  it("hides four empty weeks of someone who was active before them", async () => {
    renderPage(reader({ activity: activity([], [0, 4]) }));
    await loaded("Serie");
    expect(screen.queryByRole("region", { name: "Letzte 4 Wochen" })).toBeNull();
  });

  it("shows neither card to someone who was never active; the notes stand alone", async () => {
    renderPage(newServer({ notes: { total: 1, notes: [note("a", 24, "Geist")] } }));
    const notes = await loaded("Meine Notizen");
    await waitFor(() => expect(screen.queryByRole("region", { name: "Serie" })).toBeNull());
    expect(screen.queryByRole("region", { name: "Letzte 4 Wochen" })).toBeNull();
    expect(notes.parentElement?.children).toHaveLength(1);
  });

  it("asks once more in UTC when the server does not know the time zone", async () => {
    const zone = vi
      .spyOn(Intl.DateTimeFormat.prototype, "resolvedOptions")
      .mockReturnValue({ timeZone: "Mars/Base" } as Intl.ResolvedDateTimeFormatOptions);
    try {
      const server = reader({ unknownZones: ["Mars/Base"] });
      renderPage(server);
      expect(text(await loaded("Serie"))).toContain("1 Tag in Folge");
      expect(activityRequests(server)).toEqual([
        "/dashboard/activity?timeZone=Mars%2FBase",
        "/dashboard/activity?timeZone=UTC",
      ]);
    } finally {
      zone.mockRestore();
    }
  });

  it("does not ask in UTC after another error, leaves Weiterlesen alone and loads again on request", async () => {
    const server = reader({ activity: "error" });
    renderPage(server);
    const streak = await card("Serie");
    await within(streak).findByRole("alert");
    expect(activityRequests(server)).toHaveLength(1);
    const reading = await loaded(/^Weiterlesen/);
    expect(within(reading).getByText("Johannes 5")).toBeInTheDocument();
    expect(within(reading).queryByRole("alert")).toBeNull();

    server.activity = ACTIVE;
    await userEvent.click(within(streak).getByRole("button", { name: "Erneut versuchen" }));
    expect(text(await loaded("Serie"))).toContain("1 Tag in Folge");
    expect(text(await loaded("Letzte 4 Wochen"))).toContain("An 2 von 28 Tagen");
  });

  it("does not hold back Weiterlesen while loading", async () => {
    renderPage(reader({ activity: "pending" }));
    expect(text(await loaded(/^Weiterlesen/))).toContain("Johannes 5");
    expect(await card("Serie")).toHaveAttribute("aria-busy", "true");
  });

  it("is fresh on return and renders only the cards whose slice changed", async () => {
    const server = reader();
    const { router, client } = renderPage(server);
    await loaded("Serie");
    await loaded(/^Weiterlesen/);
    await loaded("Letzte 4 Wochen");
    await act(() => router.navigate("/reading"));
    server.activity = { ...ACTIVE, currentStreak: 2 };
    await act(() => router.navigate("/bible"));
    expect(await screen.findByText("2 Tage in Folge")).toBeInTheDocument();
    await waitFor(() => expect(client.isFetching()).toBe(0));

    // the query tells its cards one tick after the answer
    const refresh = () =>
      act(async () => {
        await client.refetchQueries({ queryKey: ["dashboard", "activity"] });
        await new Promise((resolve) => setTimeout(resolve, 20));
      });
    rendered.cards = [];
    await refresh();
    expect(rendered.cards).toEqual([]);

    server.activity = { ...ACTIVE, currentStreak: 3 };
    await refresh();
    expect(new Set(rendered.cards)).toEqual(new Set(["Serie"]));

    rendered.cards = [];
    server.activity = { ...ACTIVE, currentStreak: 3, pace: { ...PACE, finishMonth: "2028-01" } };
    await refresh();
    expect(new Set(rendered.cards)).toEqual(new Set(["Weiterlesen · Durchgang 1"]));
  });
});

describe("books and study goal", () => {
  afterEach(() => setCountSkippedDays(true));

  const due = { on: "2027-03-01", pagesPerDay: 25, today: 10, overdueDays: 0 };
  const speeds = {
    perCalendarDay: { pages: 5, finishOn: "2027-03-04" },
    perReadingDay: { pages: 9, finishOn: "2027-02-27" },
  };
  const absent = async () => {
    await loaded("Lesefortschritt");
    await waitFor(() => {
      expect(screen.queryByRole("region", { name: "Meine Bücher" })).toBeNull();
      expect(screen.queryByRole("region", { name: /Studienziel/ })).toBeNull();
    });
  };

  it("are absent without an open book or goal, also while loading", async () => {
    const server = newServer({ readings: "pending", goals: "pending" });
    renderPage(server);
    await absent();
    expect(server.requests.filter((url) => /book-readings|study-goals/.test(url))).toHaveLength(2);
  });

  it("are absent for someone without books", async () => {
    const { client } = renderPage(newServer());
    await waitFor(() => expect(client.isFetching()).toBe(0));
    await absent();
  });

  it("show up to three books with bar, pages and today's share or the overdue date", async () => {
    renderPage(
      newServer({
        readings: {
          readings: [
            openBook(1, "Institutio", { due }),
            openBook(2, "Confessiones", { due: { on: "2026-12-01", today: 0, overdueDays: 3 } }),
            openBook(3, "Nachfolge"),
            openBook(4, "Viertes"),
          ],
        },
      }),
    );
    const books = await loaded("Meine Bücher");
    const first = within(books).getByRole("link", { name: /Institutio/ });
    expect(first).toHaveAttribute("href", "/books/11");
    expect(text(first)).toContain("30 von 200 Seiten");
    expect(text(first)).toContain("heute 10 von 25 Seiten");
    expect(text(within(books).getByRole("link", { name: /Confessiones/ }))).toContain(
      "Seit 3 Tagen fällig",
    );
    expect(within(books).getAllByRole("listitem")).toHaveLength(3);
    expect(within(books).getByRole("link", { name: "Alle Bücher" })).toHaveAttribute(
      "href",
      "/books",
    );
    expect(screen.queryByRole("region", { name: /Studienziel/ })).toBeNull();
  });

  it("show the goal due next that has pages left, with the forecast of the switch", async () => {
    renderPage(
      newServer({
        goals: {
          goals: [
            goal(1, "Fertig", { pagesRead: 200, pagesRemaining: 0 }),
            goal(3, "Examen", { due, ...speeds }),
          ],
        },
      }),
    );
    const region = await loaded("Studienziel bis 1. März 2027");
    expect(text(region)).toContain("Examen");
    expect(text(region)).toContain("30 von 200 Seiten (15 %)");
    expect(text(region)).toContain("25 Seiten pro Tag, heute 10 von 25 Seiten");
    expect(text(region)).toContain(
      "Bei diesem Tempo fertig am 4. März 2027, 3 Tage nach dem Termin",
    );
    expect(within(region).getByRole("link", { name: "Zum Studienziel" })).toHaveAttribute(
      "href",
      "/books/goals/3",
    );
    expect(screen.queryByRole("region", { name: "Meine Bücher" })).toBeNull();

    act(() => setCountSkippedDays(false));
    expect(text(region)).toContain(
      "Bei diesem Tempo fertig am 27. Februar 2027, 2 Tage vor dem Termin",
    );
  });

  it("word an overdue goal neutrally, and say when there is no forecast", async () => {
    renderPage(
      newServer({
        goals: {
          goals: [
            goal(3, "Examen", {
              due: { on: "2027-03-01", today: 0, overdueDays: 2 },
              noForecast: "tooFewReadingDays",
            }),
          ],
        },
      }),
    );
    const region = await loaded("Studienziel bis 1. März 2027");
    expect(text(region)).toContain(
      "Seit 2 Tagen fällig. Termin war der 1. März 2027, offen sind 170 Seiten.",
    );
    expect(text(region)).toContain("Noch keine Prognose");
  });

  it("keep the first goal when all pages of every one are read", async () => {
    renderPage(
      newServer({
        goals: { goals: [goal(1, "Fertig", { pagesRead: 200, pagesRemaining: 0 })] },
      }),
    );
    const region = await loaded("Studienziel bis 1. März 2027");
    expect(text(region)).toContain("Alle Seiten sind gelesen.");
  });

  it("offer to load again after an error", async () => {
    const server = newServer({ readings: "error", goals: "error" });
    renderPage(server);
    const books = await loaded("Meine Bücher");
    const study = await loaded("Studienziel");
    expect(within(study).getByRole("button", { name: "Erneut versuchen" })).toBeInTheDocument();
    server.readings = { readings: [openBook(1, "Institutio")] };
    await userEvent.click(within(books).getByRole("button", { name: "Erneut versuchen" }));
    expect(await screen.findByRole("link", { name: /Institutio/ })).toBeInTheDocument();
  });

  it("show the new numbers after pages were recorded elsewhere", async () => {
    const server = newServer({
      readings: { readings: [openBook(1, "Institutio", { due: { ...due, today: 0 } })] },
    });
    const { router } = renderPage(server);
    await screen.findByText("heute 0 von 25 Seiten");
    await act(() => router.navigate("/books/11"));
    server.readings = { readings: [openBook(1, "Institutio", { due, pagesRead: 40 })] };
    await act(() => router.navigate("/bible"));
    expect(await screen.findByText("heute 10 von 25 Seiten")).toBeInTheDocument();
  });
});
