import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { ToastProvider } from "@/components/Toast";
import { localToday } from "@/lib/readings/rules";
import { DOGMATICS, fakeGoals, type GoalStart, HISTORY } from "@/test/fakeGoals";
import { refusal } from "@/test/fakeReadings";
import { LibraryBookPage } from "./LibraryBookPage";
import { LibraryPage } from "./LibraryPage";
import { EditStudyGoalPage, NewStudyGoalPage } from "./StudyGoalFormPage";
import { StudyGoalPage } from "./StudyGoalPage";

const auth = vi.hoisted(() => ({ status: "authenticated", user: { userId: 1 } }));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

/** Renders of the picked rows of the picker, counted by their icons. */
const renders = vi.hoisted(() => ({ icons: 0 }));
vi.mock("@/components/Icon", async (original) => {
  const module = await original<typeof import("@/components/Icon")>();
  return {
    ...module,
    Icon: (props: Parameters<typeof module.Icon>[0]) => {
      renders.icons += 1;
      return module.Icon(props);
    },
  };
});

beforeEach(() => {
  auth.user.userId = 1;
  renders.icons = 0;
});
afterEach(() => vi.restoreAllMocks());

const newClient = (staleTime = 0) =>
  new QueryClient({ defaultOptions: { queries: { retry: false, staleTime } } });

function show(url: string, start: GoalStart = {}, client = newClient()) {
  const server = fakeGoals(start);
  const router = createMemoryRouter(
    [
      { path: "/books", element: <LibraryPage /> },
      { path: "/books/:id", element: <LibraryBookPage /> },
      { path: "/books/goals/new", element: <NewStudyGoalPage /> },
      { path: "/books/goals/:id", element: <StudyGoalPage /> },
      { path: "/books/goals/:id/edit", element: <EditStudyGoalPage /> },
    ],
    { initialEntries: [url] },
  );
  const { unmount } = render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { server, router, unmount, user: userEvent.setup() };
}

const button = (name: string | RegExp) => screen.findByRole("button", { name });
const link = (name: string | RegExp) => screen.findByRole("link", { name });
const bar = () => screen.getByRole("progressbar", { name: /gelesen/ });
const BOTH: GoalStart = {
  readings: [
    { book: DOGMATICS, read: 40 },
    { book: HISTORY, state: "finished" },
  ],
  goals: [{ name: "Examen", readingIds: [1, 2] }],
};

describe("study goals", () => {
  it("creates a goal with two books; pages recorded on one show in bar and daily share", async () => {
    const { server, router, user } = show("/books?tab=goals");
    expect(await screen.findByText("Noch kein Studienziel")).toBeInTheDocument();
    await user.click(await link("Neues Studienziel"));

    await user.click(await button("Studienziel anlegen"));
    expect(screen.getByText("Bitte einen Namen eingeben.")).toBeInTheDocument();
    expect(screen.getByText("Bitte ein Datum eingeben.")).toBeInTheDocument();
    expect(screen.getByText("Bitte 1 bis 50 Bücher auswählen.")).toBeInTheDocument();
    expect(server.create).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText("Name"), "Examen Dogmatik");
    await user.type(screen.getByLabelText("Termin"), "2999-01-01");
    const search = screen.getByRole("textbox", { name: "Bücher" });
    await user.click(search);
    await user.click(await screen.findByRole("option", { name: /Grundriss/ }));
    await user.click(search);
    await user.click(await screen.findByRole("option", { name: /Kirchengeschichte/ }));
    expect(screen.getAllByText(/beginnt von vorn/)).toHaveLength(2);
    expect(screen.getByText(/Zusammen 300 Seiten, davon 0 gelesen/)).toBeInTheDocument();
    expect(screen.getByText(/Seiten? pro Tag/)).toBeInTheDocument();

    // typing renders no picked book again
    const before = renders.icons;
    await user.type(screen.getByLabelText("Name"), " II");
    expect(renders.icons).toBe(before);

    await user.click(await button("Studienziel anlegen"));
    expect(server.create).toHaveBeenCalledWith({
      name: "Examen Dogmatik II",
      dueDate: "2999-01-01",
      bookIds: [1, 2],
    });
    await waitFor(() => expect(router.state.location.pathname).toBe("/books/goals/1"));
    expect(await screen.findByText("0 von 300 Seiten gelesen")).toBeInTheDocument();
    expect(screen.getByText("25 Seiten pro Tag")).toBeInTheDocument();

    await user.click(await link(/Grundriss der Dogmatik/));
    expect(await link("Examen Dogmatik II")).toHaveAttribute("href", "/books/goals/1");
    await user.type(await screen.findByLabelText("Bis Seite"), "10{Enter}");
    await waitFor(() => expect(bar()).toHaveAttribute("value", "10"));
    await user.click(await link("Examen Dogmatik II"));
    expect(await screen.findByText("10 von 300 Seiten gelesen")).toBeInTheDocument();
    expect(bar()).toHaveAttribute("value", "10");
    expect(screen.getByText("10 von 25 Seiten")).toBeInTheDocument();
  });

  it("says how each book enters the goal and keeps both readings of a merged book once", async () => {
    const { server, user } = show("/books/goals/1/edit", {
      readings: [
        { book: DOGMATICS, read: 40 },
        { book: DOGMATICS, state: "finished" },
        { book: HISTORY, state: "finished" },
      ],
      goals: [{ name: "Examen", readingIds: [1, 2] }],
    });
    // both readings of the one book
    expect(await screen.findByText(/aktueller Stand: 140 von 200 Seiten/)).toBeInTheDocument();
    await user.click(screen.getByRole("textbox", { name: "Bücher" }));
    await user.click(await screen.findByRole("option", { name: /Kirchengeschichte/ }));
    expect(screen.getByText(/schon gelesen, 200 Seiten/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /nach oben/ })).not.toBeInTheDocument();
    await user.click(await button("Änderungen speichern"));
    expect(server.update).toHaveBeenCalledWith(1, {
      name: "Examen",
      dueDate: "2999-01-01",
      bookIds: [1, 2],
      state: "open",
    });
    expect(await screen.findByText("Studienziel gespeichert.")).toBeInTheDocument();
    expect(screen.getByText(/2 Bücher/)).toBeInTheDocument();
  });

  it("finishes, reopens and gives up a goal without a question, and asks before deleting", async () => {
    const { server, router, user } = show("/books/goals/1", BOTH);
    const sent = { name: "Examen", dueDate: "2999-01-01", bookIds: [1, 2] };
    await user.click(await button("Ziel abschließen"));
    expect(server.update).toHaveBeenLastCalledWith(1, { ...sent, state: "finished" });
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    await user.click(await button("Wieder öffnen"));
    expect(server.update).toHaveBeenLastCalledWith(1, { ...sent, state: "open" });
    await user.click(await button("Aufgeben"));
    expect(server.update).toHaveBeenLastCalledWith(1, { ...sent, state: "abandoned" });
    expect(await button("Wieder öffnen")).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Ziel bearbeiten" })).not.toBeInTheDocument();
    expect(screen.queryByRole("switch")).not.toBeInTheDocument();

    await user.click(await button("Löschen"));
    const dialog = screen.getByRole("dialog");
    expect(dialog).toHaveTextContent("Die Bücher und dein Lesefortschritt bleiben erhalten.");
    expect(server.remove).not.toHaveBeenCalled();
    await user.click(within(dialog).getByRole("button", { name: "Ziel löschen" }));
    expect(server.remove).toHaveBeenCalledWith(1);
    await waitFor(() => expect(router.state.location.search).toBe("?tab=goals"));
    expect(await screen.findByText("Noch kein Studienziel")).toBeInTheDocument();
  });

  it("suggests finishing when all pages are read, but never does it alone", async () => {
    const { server } = show("/books/goals/1", {
      readings: [{ book: HISTORY, state: "finished" }],
      goals: [{ readingIds: [1] }],
    });
    expect(await screen.findByText(/Möchtest du das Ziel abschließen/)).toBeInTheDocument();
    expect(screen.getAllByRole("button", { name: "Ziel abschließen" })).toHaveLength(1);
    expect(server.update).not.toHaveBeenCalled();
  });

  it("shows an empty goal", async () => {
    show("/books/goals/1", { goals: [{}] });
    expect(await screen.findByText("Dieses Ziel zählt gerade keine Seiten.")).toBeInTheDocument();
    expect(screen.getByText(/0 Bücher/)).toBeInTheDocument();
    expect(await button("Aufgeben")).toBeInTheDocument();
  });

  it("lists open, finished and given-up goals", async () => {
    show("/books?tab=goals", {
      goals: [{ name: "A" }, { name: "B", state: "finished" }, { name: "C", state: "abandoned" }],
    });
    await link(/^A/);
    expect(screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent)).toEqual([
      "Offen",
      "Abgeschlossen",
      "Aufgegeben",
    ]);
    expect(await link("Neues Studienziel")).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Buch hinzufügen" })).not.toBeInTheDocument();
  });

  it.each([
    [400, "name", "Bitte einen Namen eingeben."],
    [400, "dueDate", "Bitte ein Datum eingeben."],
    [400, "books", "Bitte 1 bis 50 Bücher auswählen."],
    [400, "duplicateBook", "Ein Buch ist doppelt ausgewählt."],
    [400, "unknownBook", "Ein ausgewähltes Buch gibt es nicht mehr."],
    [400, "state", "Das konnte nicht gespeichert werden."],
    [404, "notFound", "Dieses Studienziel ist nicht mehr vorhanden."],
    [409, "goalClosed", "Das Ziel ist inzwischen abgeschlossen oder aufgegeben."],
  ])("shows the refusal %i %s", async (status, code, text) => {
    const { server, user } = show("/books/goals/1/edit", BOTH);
    server.update.mockRejectedValueOnce(refusal(status, code));
    await user.click(await button("Änderungen speichern"));
    expect(await screen.findByText(new RegExp(text))).toBeInTheDocument();
  });

  it("refuses a new due date in the past, and does not edit a closed goal", async () => {
    const { server, user } = show("/books/goals/1/edit", BOTH);
    const due = await screen.findByLabelText("Termin");
    await user.clear(due);
    await user.type(due, "2000-01-01");
    await user.click(await button("Änderungen speichern"));
    expect(screen.getByText("Das Datum liegt in der Vergangenheit.")).toBeInTheDocument();
    expect(server.update).not.toHaveBeenCalled();
  });

  it("leads a closed goal to its page instead of the form", async () => {
    show("/books/goals/1/edit", { goals: [{ state: "finished" }] });
    expect(await screen.findByText("Öffne das Ziel wieder, um es zu ändern.")).toBeInTheDocument();
    expect(screen.queryByLabelText("Name")).not.toBeInTheDocument();
  });

  it("says that a goal does not exist", async () => {
    show("/books/goals/9");
    expect(await screen.findByText("Dieses Studienziel gibt es nicht.")).toBeInTheDocument();
  });

  it("offers the next account its own progress, not the cached one of the last", async () => {
    // the app keeps answers for minutes and a sign-out does not empty the cache
    const client = newClient(300_000);
    const first = show("/books/goals/new", { readings: [{ book: DOGMATICS, read: 40 }] }, client);
    await first.user.click(await screen.findByRole("textbox", { name: "Bücher" }));
    const own = (await screen.findByRole("option", { name: /Grundriss/ })).textContent;
    first.unmount();

    auth.user.userId = 2;
    const second = show("/books/goals/new", {}, client);
    await second.user.click(await screen.findByRole("textbox", { name: "Bücher" }));
    const other = (await screen.findByRole("option", { name: /Grundriss/ })).textContent;
    expect(own).toMatch(/40/);
    expect(other).not.toMatch(/40/);
  });

  it("counts the pages recorded today into the number per day of the form", async () => {
    const { server } = show("/books/goals/1/edit", BOTH);
    Object.assign(server.held[0]?.entries[0] ?? {}, { readOn: localToday() });
    // 160 left and 40 of today over far more than 200 days
    expect(await screen.findByText(/1 Seite pro Tag/)).toBeInTheDocument();
  });
});
