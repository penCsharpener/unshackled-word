import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { memo } from "react";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { loadHyphenation } from "@/lib/bible/hyphenation";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { testQueryClient } from "@/test/agentFixtures";
import { json, me, stubApi } from "@/test/authHelpers";
import { NewPrintLayoutPage, PrintLayoutPage } from "./PrintLayoutPage";
import { PrintLayoutsPage } from "./PrintLayoutsPage";

// every list row renders exactly one badge: counting its renders counts the rows'
const badge = vi.hoisted(() => ({ renders: 0 }));
vi.mock("./printLayouts/LayoutStateBadge", () => ({
  LayoutStateBadge: ({ state }: { state: string }) => {
    badge.renders++;
    return <span>state-{state}</span>;
  },
}));

vi.mock("@/lib/bible/bookFont", () => ({
  useBookFont: () => ({ status: "ready", retry: () => {} }),
}));
vi.mock("@/lib/bible/bookMeasure", async () => ({
  measureBookText: (await import("@/test/fixtures/bookMeasure")).measureFromTable,
}));

const pages = vi.hoisted(() => ({ renders: 0 }));
vi.mock("@/components/BookPage", async (original) => {
  const actual = await original<typeof import("@/components/BookPage")>();
  return {
    BookPage: memo((props: Parameters<typeof actual.BookPage>[0]) => {
      pages.renders++;
      return <actual.BookPage {...props} />;
    }),
  };
});

const layout = (over: Partial<PrintLayout> = {}): PrintLayout => ({
  id: 3,
  name: "Taschenbibel",
  firstPage: 1,
  lastPage: 1312,
  columnsPerPage: 2,
  linesPerColumn: 50,
  columnWidthEm: 19.5,
  versePerLine: false,
  bookStart: "continuous",
  evenPagesLeft: true,
  openEstimatedPages: false,
  chapterInMargin: false,
  indentParagraphs: false,
  versePerLineChapters: "",
  state: "active",
  isbns: ["9783417253368"],
  recordedPages: 0,
  updatedAt: "2026-12-25T10:00:00Z",
  ...over,
});

const other = layout({
  id: 4,
  name: "Schreibrandbibel",
  isbns: ["9780306406157"],
  recordedPages: 12,
});

type Who = "anonymous" | "user" | "maintainer";

function stub(who: Who, handlers: Record<string, () => Response> = {}) {
  return stubApi({
    "GET /auth/me": () =>
      who === "anonymous"
        ? new Response("", { status: 401 })
        : json({ ...me, roles: who === "maintainer" ? ["user", "maintainer"] : ["user"] }),
    "GET /meta-bible/structure": () =>
      json({
        books: [
          {
            id: 19,
            nameDe: "Psalmen",
            nameEn: "Psalms",
            abbreviationDe: "Ps",
            abbreviationEn: "Psa",
            versesPerChapter: new Array(150).fill(6),
          },
          {
            id: 20,
            nameDe: "Sprüche",
            nameEn: "Proverbs",
            abbreviationDe: "Spr",
            abbreviationEn: "Pro",
            versesPerChapter: new Array(31).fill(30),
          },
        ],
      }),
    "GET /passageText?spans=1001001-1001010&level=200": () =>
      json({
        passages: [
          {
            bookId: 1,
            chapter: 1,
            verse: 1,
            endVerse: 10,
            verses: Array.from({ length: 10 }, (_, i) => ({
              verse: i + 1,
              text: "Und Gott sprach: Es werde Licht! und es ward Licht.",
            })),
          },
        ],
        truncated: false,
      }),
    "GET /printLayouts": () => json({ printLayouts: [layout(), other] }),
    "GET /printLayouts/3": () => json(layout()),
    ...handlers,
  });
}

function show(route: string) {
  return render(
    <QueryClientProvider client={testQueryClient()}>
      <ToastProvider>
        <MemoryRouter initialEntries={[route]}>
          <AuthProvider>
            <Routes>
              <Route path="/print-layouts" element={<PrintLayoutsPage />} />
              <Route path="/print-layouts/new" element={<NewPrintLayoutPage />} />
              <Route path="/print-layouts/:id" element={<PrintLayoutPage />} />
              <Route path="/edit/print-layouts/:id/:page" element={<p>page editor</p>} />
              <Route path="/login" element={<p>login page</p>} />
            </Routes>
          </AuthProvider>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
}

const sent = (mock: ReturnType<typeof stubApi>, method: string) =>
  mock.mock.calls
    .filter(([, init]) => init?.method === method)
    .map(([url, init]) => ({ url, body: init?.body ? JSON.parse(init.body as string) : null }));

const field = (name: string | RegExp) => screen.getByRole("textbox", { name });

beforeEach(async () => {
  // the faked font loads nothing
  await loadHyphenation();
  await i18n.changeLanguage("de");
  badge.renders = 0;
});
afterEach(() => vi.unstubAllGlobals());

describe("print editions: page map", () => {
  const start = (page: number, column: number, hebRefId: number, estimated: boolean) => ({
    page,
    column,
    hebRefId,
    position: 1,
    estimated,
  });
  const handlers = {
    "GET /printLayouts/3/columns": () =>
      json({
        printLayoutId: 3,
        columns: [
          start(1, 1, 19001001, false),
          start(1, 2, 19010001, false),
          start(2, 1, 19100001, false),
          start(2, 2, 19120001, true),
          start(3, 1, 20001001, true),
          start(3, 2, 20020001, true),
        ],
      }),
  };

  it("shows per book which pages are recorded and opens a page", async () => {
    stub("user", handlers);
    show("/print-layouts/3");
    const map = await screen.findByRole("region", { name: "Seiten je Buch" });
    expect(within(map).getByRole("heading", { level: 3 })).toHaveTextContent(
      "2 von 3 Seiten erfasst",
    );
    expect(
      within(map).getByRole("rowheader", { name: "Psalmen: 2 von 2 Seiten erfasst" }),
    ).toBeInTheDocument();
    expect(
      within(map).getByRole("rowheader", { name: "Sprüche: 0 von 1 Seiten erfasst" }),
    ).toBeInTheDocument();
    expect(
      within(map).getByRole("button", { name: "Seite 1, ab Psalmen 1,1: erfasst" }),
    ).toBeInTheDocument();
    expect(
      within(map).getByRole("button", { name: "Seite 3, etwa ab Sprüche 1,1: nicht erfasst" }),
    ).toBeInTheDocument();
    await userEvent.click(
      within(map).getByRole("button", {
        name: "Seite 2, ab Psalmen 100,1: 1 von 2 Spalten erfasst",
      }),
    );
    expect(await screen.findByText("page editor")).toBeInTheDocument();
  });

  it("opens nothing for an anonymous visitor", async () => {
    stub("anonymous", handlers);
    show("/print-layouts/3");
    await userEvent.click(await screen.findByRole("button", { name: /^Seite 1,/ }));
    expect(screen.getByRole("region", { name: "Seiten je Buch" })).toBeInTheDocument();
    expect(screen.queryByText(/Ein Klick öffnet/)).not.toBeInTheDocument();
  });
});

describe("print editions: list", () => {
  it("lists the editions with ISBN, pages, progress and state", async () => {
    stub("anonymous");
    show("/print-layouts");
    expect(await screen.findByRole("link", { name: "Taschenbibel" })).toHaveAttribute(
      "href",
      "/print-layouts/3",
    );
    expect(screen.getByText("ISBN 9783417253368")).toBeInTheDocument();
    expect(screen.getByText("0 von 1.312 Seiten")).toBeInTheDocument();
    expect(screen.getByText("12 von 1.312 Seiten")).toBeInTheDocument();
    expect(screen.getAllByText("state-active")).toHaveLength(2);
    // anonymous: no way to create
    expect(screen.queryByRole("link", { name: "Neue Ausgabe" })).not.toBeInTheDocument();
  });

  it("offers a new edition to a signed-in user", async () => {
    stub("user");
    show("/print-layouts");
    expect(await screen.findByRole("link", { name: "Neue Ausgabe" })).toBeInTheDocument();
  });

  it("searches by ISBN, also with hyphens and as ISBN-10, without rendering unchanged rows again", async () => {
    stub("anonymous");
    show("/print-layouts");
    await screen.findByRole("link", { name: "Taschenbibel" });
    const search = screen.getByRole("searchbox", { name: "Nach ISBN suchen" });
    badge.renders = 0;

    await userEvent.type(search, "978-");
    expect(screen.getAllByRole("listitem")).toHaveLength(2);
    expect(badge.renders).toBe(0);

    await userEvent.clear(search);
    await userEvent.type(search, "0-306-40615-2");
    expect(screen.getByRole("link", { name: "Schreibrandbibel" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Taschenbibel" })).not.toBeInTheDocument();

    await userEvent.clear(search);
    await userEvent.type(search, "999");
    expect(screen.getByText("Keine Ausgabe mit dieser ISBN.")).toBeInTheDocument();
  });

  it("shows a rejected edition with the reason to its author", async () => {
    stub("user", {
      "GET /printLayouts": () =>
        json({
          printLayouts: [layout({ state: "rejected", own: true, reason: "Doppelt vorhanden" })],
        }),
    });
    show("/print-layouts");
    expect(await screen.findByText(/Dein Vorschlag wurde abgelehnt/)).toHaveTextContent(
      "Begründung: Doppelt vorhanden",
    );
  });

  it("lists the user's own page suggestions with their state and reason", async () => {
    const proposal = {
      printLayoutId: 3,
      printLayoutName: "Taschenbibel",
      content: {},
      createdAt: "2026-12-25T11:00:00Z",
    };
    stub("user", {
      "GET /printLayouts/proposals/mine": () =>
        json({
          proposals: [
            { ...proposal, id: 3, page: 4, state: "pending" },
            { ...proposal, id: 2, page: 4, state: "superseded" },
            { ...proposal, id: 1, page: 2, state: "rejected", reason: "Falsche Spalte" },
          ],
        }),
    });
    show("/print-layouts");
    const mine = await screen.findByRole("region", { name: "Deine Seitenvorschläge" });
    expect(within(mine).getAllByRole("listitem")).toHaveLength(2);
    expect(within(mine).getByRole("link", { name: "Taschenbibel, Seite 4" })).toHaveAttribute(
      "href",
      "/edit/print-layouts/3/4",
    );
    expect(mine).toHaveTextContent("Offen");
    expect(mine).toHaveTextContent("Begründung: Falsche Spalte");
  });

  it("has an empty and an error state", async () => {
    stub("anonymous", { "GET /printLayouts": () => json({ printLayouts: [] }) });
    const view = show("/print-layouts");
    expect(await screen.findByText("Noch keine Druckausgaben.")).toBeInTheDocument();
    view.unmount();

    stub("anonymous", { "GET /printLayouts": () => new Response("", { status: 500 }) });
    show("/print-layouts");
    expect(await screen.findByRole("alert", {}, { timeout: 4000 })).toHaveTextContent(
      "Die Druckausgaben konnten nicht geladen werden.",
    );
  });
});

describe("print editions: details", () => {
  it("shows an anonymous visitor every field and no edit control", async () => {
    stub("anonymous");
    show("/print-layouts/3");
    expect(await screen.findByRole("heading", { name: "Taschenbibel" })).toBeInTheDocument();
    expect(screen.getByText("19,5")).toBeInTheDocument();
    expect(screen.getByText("Der Text läuft weiter")).toBeInTheDocument();
    expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });

  it("shows another user's edition read only, the own proposed one as form", async () => {
    stub("user");
    const view = show("/print-layouts/3");
    expect(await screen.findByText("Der Text läuft weiter")).toBeInTheDocument();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    view.unmount();

    stub("user", { "GET /printLayouts/3": () => json(layout({ state: "proposed", own: true })) });
    show("/print-layouts/3");
    expect(await screen.findByRole("button", { name: "Speichern" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Löschen" })).toBeInTheDocument();
  });

  it("says when the edition does not exist", async () => {
    stub("anonymous");
    show("/print-layouts/99");
    expect(await screen.findByText("Diese Druckausgabe gibt es nicht (mehr).")).toBeInTheDocument();
  });
});

describe("print editions: form", () => {
  it("sends anonymous visitors of the new form to sign in", async () => {
    stub("anonymous");
    show("/print-layouts/new");
    expect(await screen.findByText("login page")).toBeInTheDocument();
  });

  it("creates a suggestion as a user, with every setting", async () => {
    const created = layout({ id: 9, state: "proposed", own: true, name: "Neu" });
    const mock = stub("user", {
      "POST /printLayouts": () => json(created, 201),
      "GET /printLayouts/9": () => json(created),
    });
    show("/print-layouts/new");
    expect(await screen.findByText(/Du legst einen Vorschlag an/)).toBeInTheDocument();
    await userEvent.type(field("Name"), "Neu");
    await userEvent.type(field("ISBN 1"), "3-417-25336-5");
    await userEvent.click(screen.getByRole("button", { name: "Weitere ISBN" }));
    await userEvent.type(field("ISBN 2"), "978-0-306-40615-7");
    await userEvent.type(screen.getByRole("spinbutton", { name: "Letzte Seite" }), "1312");
    const width = field(/Spaltenbreite/);
    await userEvent.clear(width);
    await userEvent.type(width, "18,5");
    await userEvent.selectOptions(screen.getByRole("combobox", { name: /Beginn/ }), "newLeftPage");
    await userEvent.click(screen.getByRole("switch", { name: /Gerade Seiten/ }));
    await userEvent.click(screen.getByRole("switch", { name: /Geschätzte Seiten/ }));
    await userEvent.click(screen.getByRole("button", { name: "Vorschlag senden" }));

    expect(await screen.findByText("Vorschlag „Neu“ gesendet.")).toBeInTheDocument();
    expect(sent(mock, "POST")[0]?.body).toEqual({
      name: "Neu",
      isbns: ["3-417-25336-5", "978-0-306-40615-7"],
      firstPage: 1,
      lastPage: 1312,
      columnsPerPage: 2,
      linesPerColumn: 50,
      columnWidthEm: 18.5,
      versePerLine: false,
      bookStart: "newLeftPage",
      evenPagesLeft: false,
      openEstimatedPages: true,
      chapterInMargin: false,
      indentParagraphs: false,
      versePerLineChapters: "",
    });
    expect(await screen.findByRole("heading", { name: "Neu" })).toBeInTheDocument();
  });

  it("sends the options for chapters, paragraphs and right pages, and names a wrong chapter", async () => {
    const mock = stub("maintainer", { "PUT /printLayouts/3": () => json(layout()) });
    show("/print-layouts/3");
    const chapters = await screen.findByRole("textbox", { name: /Nur in diesen Kapiteln/ });
    await waitFor(() => expect(chapters).toBeEnabled());
    await userEvent.type(chapters, "Ps; Spr 32");
    expect(screen.queryByText(/kein Bibelbuch/)).not.toBeInTheDocument();
    await userEvent.tab();
    expect(screen.getByText("„Spr 32“ ist kein Bibelbuch oder kein Kapitel davon.")).toBeVisible();
    expect(chapters).toHaveAttribute("aria-invalid", "true");
    await userEvent.type(chapters, "{Backspace}1");
    expect(screen.getByText("151 Kapitel erkannt.")).toBeVisible();
    await userEvent.click(screen.getByRole("switch", { name: "Kapitelzahlen stehen am Rand" }));
    await userEvent.click(screen.getByRole("switch", { name: "Absätze sind eingerückt" }));
    await userEvent.selectOptions(screen.getByRole("combobox", { name: /Beginn/ }), "newRightPage");
    await userEvent.click(screen.getByRole("button", { name: "Speichern" }));
    await waitFor(() => expect(sent(mock, "PUT")).toHaveLength(1));
    expect(sent(mock, "PUT")[0]?.body).toMatchObject({
      chapterInMargin: true,
      indentParagraphs: true,
      versePerLineChapters: "19001-19150 20031",
      bookStart: "newRightPage",
    });
  });

  it("previews the column width with Genesis 1:1-10 while it is typed", async () => {
    stub("maintainer");
    show("/print-layouts/3");
    const preview = await screen.findByRole("region", { name: "Vorschau der Spaltenbreite" });
    const lines = () => preview.querySelectorAll(".book-line").length;
    expect(await within(preview).findByText(/^Bei 19,5 Geviert füllt/)).toBeVisible();
    expect(preview).toHaveTextContent(/1\. Mose 1,1–10/);
    const before = lines();

    const width = field(/Spaltenbreite/);
    await userEvent.clear(width);
    // half typed or out of range: the last usable width stays
    await userEvent.type(width, "4");
    expect(within(preview).getByText(/^Bei 19,5 Geviert/)).toBeVisible();
    expect(lines()).toBe(before);
    await userEvent.type(width, "0");
    expect(within(preview).getByText(/^Bei 40 Geviert/)).toBeVisible();
    expect(lines()).toBeLessThan(before);

    // other fields do not lay the column out again
    const renders = pages.renders;
    await userEvent.type(field("Name"), "abc");
    expect(pages.renders).toBe(renders);

    await userEvent.click(screen.getByRole("switch", { name: /Jeder Vers beginnt/ }));
    expect(lines()).toBe(10);
  });

  it("keeps the form usable when the preview has no text", async () => {
    stub("maintainer", {
      "GET /passageText?spans=1001001-1001010&level=200": () => new Response("", { status: 500 }),
    });
    show("/print-layouts/3");
    expect(await screen.findByText("Die Vorschau konnte nicht geladen werden.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Speichern" })).toBeEnabled();
  });

  it("shows the chosen chapters to a reader", async () => {
    stub("anonymous", {
      "GET /printLayouts/3": () =>
        json(layout({ versePerLineChapters: "19001-19150 20010-20029" })),
    });
    show("/print-layouts/3");
    expect(await screen.findByText("Ps; Spr 10–29")).toBeInTheDocument();
  });

  it("creates an active edition as a maintainer", async () => {
    const created = layout({ id: 9, name: "Neu" });
    const mock = stub("maintainer", {
      "POST /printLayouts": () => json(created, 201),
      "GET /printLayouts/9": () => json(created),
    });
    show("/print-layouts/new");
    expect(await screen.findByText(/sofort für alle sichtbar/)).toBeInTheDocument();
    await userEvent.type(field("Name"), "Neu");
    await userEvent.click(screen.getByRole("button", { name: "Anlegen" }));
    expect(await screen.findByText("„Neu“ angelegt.")).toBeInTheDocument();
    expect(sent(mock, "POST")[0]?.body.isbns).toEqual([]);
  });

  it("gives check digit feedback at the ISBN field", async () => {
    stub("user");
    show("/print-layouts/new");
    const isbn = await screen.findByRole("textbox", { name: "ISBN 1" });
    await userEvent.type(isbn, "9783417253361");
    expect(screen.getByText("Die Prüfziffer stimmt nicht.")).toBeInTheDocument();
    expect(isbn).toHaveAttribute("aria-invalid", "true");
    await userEvent.clear(isbn);
    await userEvent.type(isbn, "3417253365");
    await userEvent.tab();
    expect(
      screen.getByText("Prüfziffer stimmt. Wird als 9783417253368 gespeichert."),
    ).toBeInTheDocument();
    await userEvent.clear(isbn);
    await userEvent.type(isbn, "123");
    await userEvent.tab();
    expect(screen.getByText("Eine ISBN hat 10 oder 13 Stellen.")).toBeInTheDocument();
  });

  const cases: [Record<string, unknown>, () => HTMLElement | null, RegExp][] = [
    [{ code: "name" }, () => field("Name"), /1 bis 120 Zeichen/],
    [
      { code: "pageRange" },
      () => screen.getByRole("spinbutton", { name: "Erste Seite" }),
      /mindestens 1 sein/,
    ],
    [
      { code: "recordedPagesOutside", pages: 3 },
      () => screen.getByRole("spinbutton", { name: "Letzte Seite" }),
      /3 erfasste Seiten passen nicht zu den neuen Angaben/,
    ],
    [
      { code: "columnsPerPage" },
      () => screen.getByRole("combobox", { name: /Spalten je Seite/ }),
      /1 oder 2 Spalten/,
    ],
    [
      { code: "linesPerColumn" },
      () => screen.getByRole("spinbutton", { name: "Zeilen je Spalte" }),
      /30 bis 70 Zeilen/,
    ],
    [{ code: "columnWidth" }, () => field(/Spaltenbreite/), /zwischen 16 und 44 Geviert/],
    [
      { code: "bookStart" },
      () => screen.getByRole("combobox", { name: /Beginn/ }),
      /wie ein biblisches Buch beginnt/,
    ],
    [{ code: "tooManyIsbns" }, () => null, /höchstens 50 ISBN/],
    [
      { code: "isbnFormat", isbn: "9783417253368" },
      () => field("ISBN 1"),
      /„9783417253368“ ist keine ISBN/,
    ],
    [
      { code: "isbnCheckDigit", isbn: "9783417253368" },
      () => field("ISBN 1"),
      /Die Prüfziffer von „9783417253368“/,
    ],
    [{ code: "notAllowed" }, () => null, /Das dürfen nur Maintainer/],
    [{ code: "notFound" }, () => null, /gibt es nicht \(mehr\)/],
    [{ code: "tooManyProposedLayouts" }, () => null, /schon 10 Vorschläge/],
  ];

  it.each(cases)("shows the API's %o at its place", async (problem, target, text) => {
    stub("maintainer", { "PUT /printLayouts/3": () => json(problem, 409) });
    show("/print-layouts/3");
    await userEvent.click(await screen.findByRole("button", { name: "Speichern" }));
    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent(text);
    const at = target();
    if (at) {
      expect(at).toHaveAttribute("aria-invalid", "true");
      await waitFor(() => expect(document.activeElement).toHaveAttribute("aria-invalid", "true"));
      // the field's hint or error is announced with it
      if (!["pageRange", "recordedPagesOutside"].includes(problem.code as string)) {
        expect(at).toHaveAccessibleDescription(expect.stringMatching(text));
      }
    }
  });

  it("names the edition that has the ISBN, with a link, until the field changes", async () => {
    stub("maintainer", {
      "PUT /printLayouts/3": () =>
        json(
          {
            code: "isbnInUse",
            isbn: "9783417253368",
            printLayoutId: 4,
            printLayoutName: "Schreibrandbibel",
          },
          409,
        ),
    });
    show("/print-layouts/3");
    await userEvent.click(await screen.findByRole("button", { name: "Speichern" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "gehört schon zur Ausgabe „Schreibrandbibel“",
    );
    expect(screen.getByRole("link", { name: "„Schreibrandbibel“ ansehen" })).toHaveAttribute(
      "href",
      "/print-layouts/4",
    );
    await userEvent.type(field("ISBN 1"), "1");
    expect(screen.queryByRole("link", { name: /ansehen/ })).not.toBeInTheDocument();
  });

  it("does not name an edition the caller may not see, and speaks English", async () => {
    await i18n.changeLanguage("en");
    stub("maintainer", {
      "PUT /printLayouts/3": () => json({ code: "isbnInUse", isbn: "9783417253368" }, 409),
    });
    show("/print-layouts/3");
    await userEvent.click(await screen.findByRole("button", { name: "Save" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "ISBN 9783417253368 already belongs to another edition.",
    );
    expect(screen.queryByRole("link", { name: /View/ })).not.toBeInTheDocument();
  });

  it("saves changes of an edition", async () => {
    const mock = stub("maintainer", {
      "PUT /printLayouts/3": () => json(layout({ name: "Anders" })),
    });
    show("/print-layouts/3");
    const name = await screen.findByRole("textbox", { name: "Name" });
    await userEvent.clear(name);
    await userEvent.type(name, "Anders");
    await userEvent.click(screen.getByRole("button", { name: "Speichern" }));
    expect(await screen.findByText("„Anders“ gespeichert.")).toBeInTheDocument();
    expect(sent(mock, "PUT")[0]?.body).toMatchObject({
      id: 3,
      name: "Anders",
      columnWidthEm: 19.5,
    });
  });

  it("deletes only after the confirmation", async () => {
    const mock = stub("maintainer", {
      "DELETE /printLayouts/3": () => new Response(null, { status: 204 }),
    });
    show("/print-layouts/3");
    await userEvent.click(await screen.findByRole("button", { name: "Löschen" }));
    const dialog = screen.getByRole("dialog");
    expect(sent(mock, "DELETE")).toHaveLength(0);
    await userEvent.click(within(dialog).getByRole("button", { name: "Abbrechen" }));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Löschen" }));
    await userEvent.click(screen.getByRole("button", { name: "Endgültig löschen" }));
    expect(await screen.findByRole("heading", { name: "Druckausgaben" })).toBeInTheDocument();
    expect(sent(mock, "DELETE")).toHaveLength(1);
  });
});

describe("print editions: recording", () => {
  it("links the editor for signed-in users only", async () => {
    stub("user");
    const signedIn = show("/print-layouts/3");
    expect(await screen.findByRole("link", { name: "Seite erfassen" })).toHaveAttribute(
      "href",
      "/edit/print-layouts/3/1",
    );
    signedIn.unmount();
    stub("anonymous");
    show("/print-layouts/3");
    expect(await screen.findByRole("heading", { name: "Taschenbibel" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Seite erfassen" })).not.toBeInTheDocument();
  });
});
