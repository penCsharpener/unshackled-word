import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, type LinkProps, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { json, me } from "@/test/authHelpers";
import { fixtureStructure } from "@/test/fixtures/bibleStructure";
import { BiblePage } from "./BiblePage";

/** Addresses of the rendered links: a card that renders again adds its address again. */
const rendered = vi.hoisted(() => ({ links: [] as string[] }));
vi.mock("react-router", async (importOriginal) => {
  const actual = await importOriginal<typeof import("react-router")>();
  return {
    ...actual,
    Link: (props: LinkProps) => {
      rendered.links.push(String(props.to));
      return <actual.Link {...props} />;
    },
  };
});

beforeEach(() => i18n.changeLanguage("de").then(() => undefined));
afterEach(() => vi.unstubAllGlobals());

const COUNTS = { agent: 267, lxx: 23475, notes: 1, speakers: 2, tsk: 1, printLayouts: 0 };
/** Answer of the open counts and how often they were asked for. */
const server: { counts: typeof COUNTS | "error" | "pending"; asked: number } = {
  counts: COUNTS,
  asked: 0,
};
beforeEach(() => Object.assign(server, { counts: COUNTS, asked: 0 }));

type Session = string[] | "anonymous" | "loading";

/** The personal cards get empty answers (their tests: `dashboard/cards.test.tsx`); every other request answers with the structure, or fails when `structure` is false. */
function renderPage(session: Session, { route = "/bible", structure = true } = {}) {
  vi.stubGlobal(
    "fetch",
    vi.fn((url: string) => {
      if (url.endsWith("/auth/me")) {
        if (session === "loading") return new Promise(() => {});
        return Promise.resolve(
          session === "anonymous"
            ? new Response("", { status: 401 })
            : json({ ...me, roles: session }),
        );
      }
      if (url.endsWith("/maintainer/open-counts")) {
        server.asked += 1;
        if (server.counts === "pending") return new Promise(() => {});
        return Promise.resolve(
          server.counts === "error" ? new Response("", { status: 500 }) : json(server.counts),
        );
      }
      // an account without any data
      if (url.includes("/dashboard/activity"))
        return Promise.resolve(json({ days: [], currentStreak: 0, longestStreak: 0 }));
      if (url.includes("/reading/passes")) return Promise.resolve(json({ passes: [] }));
      if (url.includes("/vocab/courses")) return Promise.resolve(json({ courses: [] }));
      if (url.includes("/notes/mine")) return Promise.resolve(json({ total: 0, notes: [] }));
      return Promise.resolve(
        structure ? json(fixtureStructure) : new Response("", { status: 500 }),
      );
    }),
  );
  const router = createMemoryRouter(
    [
      { path: "/bible", element: <BiblePage /> },
      { path: "*", element: <p>Andere Seite</p> },
    ],
    { initialEntries: ["/about", route] },
  );
  render(
    <QueryClientProvider
      client={
        new QueryClient({
          // the stale time of the app
          defaultOptions: { queries: { retry: false, staleTime: 5 * 60 * 1000 } },
        })
      }
    >
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  return router;
}

/** Heading of each link group with the labels of its cards. */
const groups = () =>
  Object.fromEntries(
    screen.getAllByRole("heading", { level: 2 }).flatMap((heading) => {
      const section = heading.closest("section[aria-labelledby^=dashboard-group]");
      return section
        ? [
            [
              heading.textContent,
              within(section as HTMLElement)
                .getAllByRole("link")
                .map((link) => link.querySelector("[id$=-label]")?.textContent),
            ],
          ]
        : [];
    }),
  );

const STUDY = {
  Studieren: [
    "Vokabeln",
    "Lernen",
    "Grammatik",
    "Druckausgaben",
    "Farbebenen",
    "Wortgruppen",
    "Über",
  ],
};
const MINE = {
  "Meine Inhalte": ["Lesefortschritt", "Meine Notizen", "Bücher", "Lemmata bearbeiten"],
};
const MAINTAINER = {
  Prüfen: [
    "KI-Vorschläge",
    "LXX prüfen",
    "Notizen prüfen",
    "Sprecher prüfen",
    "TSK-Vorschläge",
    "Druckvorschläge",
  ],
  Bearbeiten: ["Vokabeln bearbeiten", "Stapel-Ersetzung", "Bibliothek pflegen"],
  Daten: ["Datenqualität", "Wartung", "Import/Export Daten"],
};

describe("BiblePage", () => {
  it("renders the title and the picker with the chapters of the first book", async () => {
    renderPage("anonymous");
    expect(screen.getByRole("heading", { level: 1, name: "Bibel" })).toBeInTheDocument();
    expect(await screen.findByRole("link", { name: "1. Mose 1" })).toBeInTheDocument();
  });

  it("shows an anonymous visitor the public pages and the sign-in card only", async () => {
    renderPage("anonymous");
    expect(await screen.findByRole("link", { name: "Anmelden" })).toHaveAttribute("href", "/login");
    expect(groups()).toEqual({ ...STUDY, "Mit Konto": ["Anmelden"] });
    expect(screen.getByRole("link", { name: "Grammatik" })).toHaveAttribute("href", "/grammar");
    expect(screen.queryByRole("tablist")).toBeNull();
  });

  it("shows a plain user the own pages and no tabs, even with the address of the maintainer tab", async () => {
    renderPage(["user"], { route: "/bible?tab=maintainer" });
    await screen.findByRole("heading", { name: "Meine Inhalte" });
    expect(groups()).toEqual({ ...MINE, ...STUDY, Konto: ["Passkeys", "Passwort ändern"] });
    expect(Object.keys(groups())).toEqual(["Meine Inhalte", "Studieren", "Konto"]);
    expect(screen.queryByRole("tablist")).toBeNull();
    expect(await screen.findByRole("link", { name: "1. Mose 1" })).toBeInTheDocument();
  });

  it("shows no link group and no tab while the session is loading", async () => {
    renderPage("loading");
    expect(await screen.findByRole("link", { name: "1. Mose 1" })).toBeInTheDocument();
    expect(groups()).toEqual({});
    expect(screen.queryByRole("tablist")).toBeNull();
  });

  it("does not flash the overview on the maintainer tab while the session is loading", () => {
    renderPage("loading", { route: "/bible?tab=maintainer" });
    expect(screen.getByRole("heading", { level: 1 })).toBeInTheDocument();
    expect(screen.queryAllByRole("heading", { level: 2 })).toEqual([]);
  });

  it("keeps the links when the list of books fails", async () => {
    renderPage("anonymous", { structure: false });
    expect(await screen.findByRole("alert")).toHaveTextContent("Die Bücherliste");
    expect(await screen.findByRole("link", { name: "Grammatik" })).toBeInTheDocument();
  });

  it("opens the maintainer tab from the address, without Administration for a maintainer", async () => {
    renderPage(["user", "maintainer"], { route: "/bible?tab=maintainer" });
    expect(await screen.findByRole("tab", { name: "Pflege", selected: true })).toBeInTheDocument();
    expect(groups()).toEqual(MAINTAINER);
    expect(screen.queryByRole("link", { name: "1. Mose 1" })).toBeNull();
  });

  it("shows an admin the group Administration", async () => {
    renderPage(["user", "admin"], { route: "/bible?tab=maintainer" });
    await screen.findByRole("tab", { name: "Pflege" });
    expect(groups()).toEqual({
      ...MAINTAINER,
      Administration: [
        "Benutzer",
        "Benutzer anlegen",
        "Einladungen",
        "Admin-Protokoll",
        "Einstellungen",
        "Ersteinrichtung",
      ],
    });
  });

  it("keeps the tab in the address, next to other parameters and without a history entry", async () => {
    const router = renderPage(["user", "maintainer"], { route: "/bible?x=1" });
    await userEvent.click(await screen.findByRole("tab", { name: "Pflege" }));
    expect(router.state.location.search).toBe("?x=1&tab=maintainer");
    expect(router.state.historyAction).toBe("REPLACE");
    await userEvent.click(screen.getByRole("tab", { name: "Übersicht" }));
    expect(router.state.location.search).toBe("?x=1");
    expect(groups()).toEqual({
      ...MINE,
      ...STUDY,
      Konto: ["Passkeys", "Passwort ändern", "KI-Schlüssel"],
    });
  });
});

describe("open counts of the maintainer tab", () => {
  const MAINTAINER_TAB = { route: "/bible?tab=maintainer" };

  it("are shown on the six review cards only", async () => {
    renderPage(["user", "maintainer"], MAINTAINER_TAB);
    expect(
      await screen.findByRole("link", { name: "KI-Vorschläge 267 offen" }),
    ).toBeInTheDocument();
    for (const name of [
      "LXX prüfen 23.475 offen",
      "Notizen prüfen 1 offen",
      "Sprecher prüfen 2 offen",
      "TSK-Vorschläge 1 offen",
      "Druckvorschläge 0 offen",
    ]) {
      expect(screen.getByRole("link", { name })).toBeInTheDocument();
    }
    expect(screen.getAllByTitle(/offen$/)).toHaveLength(6);
  });

  it.each<[string, Session, string]>([
    ["an anonymous visitor", "anonymous", "/bible?tab=maintainer"],
    ["a plain user", ["user"], "/bible?tab=maintainer"],
    ["a maintainer on the overview", ["user", "maintainer"], "/bible"],
  ])("are not asked for by %s", async (_, session, route) => {
    renderPage(session, { route });
    await screen.findByRole("link", { name: "1. Mose 1" });
    await screen.findByRole("link", { name: "Grammatik" });
    expect(server.asked).toBe(0);
  });

  it("do not keep the links waiting", async () => {
    server.counts = "pending";
    renderPage(["user", "maintainer"], MAINTAINER_TAB);
    expect(await screen.findByRole("link", { name: "LXX prüfen" })).toBeInTheDocument();
    expect(screen.queryByTitle(/offen$/)).toBeNull();
    expect(screen.queryByText(/konnte nicht geladen/)).toBeNull();
  });

  it("leave the links without badges after an error, with one message and a new try", async () => {
    server.counts = "error";
    renderPage(["user", "maintainer"], MAINTAINER_TAB);
    expect(await screen.findByText(/Zahl der offenen Einträge/)).toHaveAttribute("role", "status");
    expect(screen.getByRole("link", { name: "LXX prüfen" })).toHaveAttribute("href", "/edit/lxx");
    expect(screen.queryByTitle(/offen$/)).toBeNull();
    expect(screen.queryByRole("alert")).toBeNull();

    server.counts = COUNTS;
    await userEvent.click(screen.getByRole("button", { name: "Erneut versuchen" }));
    expect(
      await screen.findByRole("link", { name: "LXX prüfen 23.475 offen" }),
    ).toBeInTheDocument();
    expect(screen.queryByText(/Zahl der offenen Einträge/)).toBeNull();
  });

  it("are asked again on return; only the card with a new number renders again", async () => {
    const router = renderPage(["user", "maintainer"], MAINTAINER_TAB);
    await screen.findByRole("link", { name: "Notizen prüfen 1 offen" });
    await act(() => router.navigate("/edit/notes"));
    await screen.findByText("Andere Seite");

    let release = () => {};
    const answer = new Promise<void>((resolve) => {
      release = resolve;
    });
    const fetchNow = globalThis.fetch;
    vi.stubGlobal("fetch", async (url: string) => {
      if (url.endsWith("/maintainer/open-counts")) await answer;
      return fetchNow(url);
    });
    server.counts = { ...COUNTS, notes: 0 };
    await act(() => router.navigate("/bible?tab=maintainer"));
    const link = await screen.findByRole("link", { name: "Notizen prüfen 1 offen" });
    rendered.links = [];
    release();
    await screen.findByRole("link", { name: "Notizen prüfen 0 offen" });
    expect(rendered.links).toEqual([link.getAttribute("href")]);
  });

  it("are asked again when the tab is opened again, and never show an old number after an error", async () => {
    renderPage(["user", "maintainer"], MAINTAINER_TAB);
    await screen.findByRole("link", { name: "Notizen prüfen 1 offen" });
    await userEvent.click(screen.getByRole("tab", { name: "Übersicht" }));
    server.counts = "error";
    await userEvent.click(screen.getByRole("tab", { name: "Pflege" }));
    await waitFor(() => expect(screen.queryByTitle(/offen$/)).toBeNull());
    expect(server.asked).toBe(2);
  });
});
