import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider, useLocation } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { fakePass, newServer, stubReadingServer } from "@/test/readingServer";
import { ReadingPage } from "./ReadingPage";

/** Rendered `Button`s by accessible name: shows which verse cells render. */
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

function Where() {
  const location = useLocation();
  return <p data-testid="where">{location.pathname + location.search + location.hash}</p>;
}

function renderPage(entry = "/reading") {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter(
    [
      { path: "/reading", element: <ReadingPage /> },
      { path: "/bible/:bookId/:chapter", element: <Where /> },
      { path: "/login", element: <p>Anmelden</p> },
    ],
    { initialEntries: [entry] },
  );
  render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <AuthProvider>
          <RouterProvider router={router} />
        </AuthProvider>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { router };
}

const verse = (n: number) => screen.getByRole("button", { name: `Vers ${n} gelesen` });
const where = () => screen.findByTestId("where");

beforeEach(async () => {
  // jsdom does not implement it
  Element.prototype.scrollIntoView = vi.fn();
  renders.labels.length = 0;
  await i18n.changeLanguage("de");
});
afterEach(() => vi.unstubAllGlobals());

describe("ReadingPage", () => {
  it("asks anonymous visitors to sign in", async () => {
    stubReadingServer(newServer(), false);
    renderPage();
    expect(await screen.findByText("Anmelden")).toBeInTheDocument();
  });

  it("explains that there is no read-through yet", async () => {
    stubReadingServer(newServer());
    renderPage();
    expect(await screen.findByText(/Noch kein Lesedurchgang\. Lege/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Neu" })).toBeInTheDocument();
  });

  it("shows totals from the overview, books, chapters and the verse grid of the chosen chapter", async () => {
    const server = newServer();
    fakePass(server, "Durchgang 1", {
      active: true,
      ticks: [
        [43, 3, 1],
        [43, 3, 2],
      ],
    });
    server.last.set(7, "43:3");
    stubReadingServer(server);
    renderPage();
    expect(await screen.findByText("Gesamt: 2 von 21 Versen gelesen (9 %)")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Johannes, 2 von 15 Versen gelesen" }),
    ).toHaveAttribute("aria-pressed", "true");
    expect(
      screen.getByRole("button", { name: "Kapitel 3, 2 von 6 Versen gelesen" }),
    ).toHaveAttribute("aria-pressed", "true");
    expect(
      await screen.findByRole("heading", { name: "Johannes 3: 2 von 6 Versen" }),
    ).toBeInTheDocument();
    await screen.findByRole("group", { name: "Verse von Johannes 3" });
    expect(await screen.findAllByRole("button", { name: /^Vers \d gelesen$/ })).toHaveLength(6);
  });

  it("marks verses in the shown read-through and refreshes the totals", async () => {
    const server = newServer();
    fakePass(server, "Durchgang 1", { active: true });
    stubReadingServer(server);
    renderPage("/reading?book=43&chapter=1");
    await screen.findByRole("heading", { name: "Johannes 1: 0 von 4 Versen" });
    await screen.findByRole("group", { name: "Verse von Johannes 1" });
    await waitFor(() => expect(verse(1)).toBeEnabled());
    renders.labels.length = 0;
    await userEvent.click(verse(2));
    // a tick re-renders its own verse only
    expect(renders.labels.filter((label) => label.startsWith("Vers "))).toEqual(["Vers 2 gelesen"]);
    expect(await screen.findByText("Gesamt: 1 von 21 Versen gelesen (4 %)")).toBeInTheDocument();
    expect(server.puts).toHaveLength(1);
    expect(server.puts[0]?.body).toMatchObject({ passId: 7, verses: [2], read: true });
    expect(
      screen.getByRole("button", { name: "Kapitel 1, 1 von 4 Versen gelesen" }),
    ).toBeInTheDocument();
    expect(
      await screen.findByText("Vers 2 gelesen", { selector: "[role=status] *, [role=status]" }),
    ).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Kapitel gelesen" }));
    expect(await screen.findByText("Gesamt: 4 von 21 Versen gelesen (19 %)")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Kapitel 1, 4 von 4 Versen gelesen" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Kapitel ungelesen" })).toBeInTheDocument();
  });

  it("keeps book and chapter in the URL so back returns to the previous choice", async () => {
    const server = newServer();
    fakePass(server, "Durchgang 1", { active: true });
    stubReadingServer(server);
    const { router } = renderPage("/reading?book=43&chapter=1");
    await screen.findByRole("heading", { name: "Johannes 1: 0 von 4 Versen" });
    await userEvent.click(
      screen.getByRole("button", { name: "Kapitel 3, 0 von 6 Versen gelesen" }),
    );
    await screen.findByRole("heading", { name: "Johannes 3: 0 von 6 Versen" });
    expect(router.state.location.search).toBe("?book=43&chapter=3");
    await userEvent.click(screen.getByRole("button", { name: "1. Mose, 0 von 6 Versen gelesen" }));
    await screen.findByRole("heading", { name: "1. Mose 1: 0 von 3 Versen" });
    await router.navigate(-1);
    await screen.findByRole("heading", { name: "Johannes 3: 0 von 6 Versen" });
    await router.navigate(-1);
    await screen.findByRole("heading", { name: "Johannes 1: 0 von 4 Versen" });
  });

  it("continues at the first unread verse of the chapter marked last", async () => {
    const server = newServer();
    fakePass(server, "Durchgang 1", {
      active: true,
      ticks: [
        [43, 2, 1],
        [43, 2, 2],
        [43, 2, 4],
      ],
    });
    server.last.set(7, "43:2");
    stubReadingServer(server);
    renderPage();
    await userEvent.click(await screen.findByRole("button", { name: "Weiterlesen" }));
    expect(await where()).toHaveTextContent("/bible/43/2#v3");
  });

  it("continues with the next chapter when the last one is complete", async () => {
    const server = newServer();
    fakePass(server, "Durchgang 1", {
      active: true,
      ticks: [
        [43, 1, 1],
        [43, 1, 2],
        [43, 1, 3],
        [43, 1, 4],
      ],
    });
    server.last.set(7, "43:1");
    stubReadingServer(server);
    renderPage();
    await userEvent.click(await screen.findByRole("button", { name: "Weiterlesen" }));
    expect(await where()).toHaveTextContent("/bible/43/2");
    expect(await where()).not.toHaveTextContent("#");
  });

  it("starts an empty read-through at Genesis 1", async () => {
    const server = newServer();
    fakePass(server, "Durchgang 1", { active: true });
    stubReadingServer(server);
    renderPage();
    await userEvent.click(await screen.findByRole("button", { name: "Weiterlesen" }));
    expect(await where()).toHaveTextContent("/bible/1/1");
  });

  it("shows a finished read-through read-only with a way to reopen it", async () => {
    const server = newServer();
    fakePass(server, "Durchgang 1", { finished: true, ticks: [[43, 1, 1]] });
    stubReadingServer(server);
    renderPage("/reading?book=43&chapter=1");
    await screen.findByRole("group", { name: "Verse von Johannes 1" });
    await waitFor(() => expect(verse(1)).toHaveAttribute("aria-pressed", "true"));
    expect(verse(2)).toBeDisabled();
    expect(screen.getByRole("button", { name: "Kapitel gelesen" })).toBeDisabled();
    expect(screen.getByText(/Dieser Lesedurchgang ist beendet/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Wieder öffnen" }));
    await waitFor(() => expect(verse(2)).toBeEnabled());
    expect(server.passes[0]?.isActive).toBe(true);
  });

  it("switches the read-through and shows the old ticks again after switching back", async () => {
    const server = newServer();
    fakePass(server, "Durchgang 1", { active: true, ticks: [[43, 3, 1]] });
    stubReadingServer(server);
    renderPage("/reading?book=43&chapter=3");
    await screen.findByText("Gesamt: 1 von 21 Versen gelesen (4 %)");
    await userEvent.click(screen.getByRole("button", { name: "Neu" }));
    const dialog = screen.getByRole("dialog");
    await userEvent.clear(within(dialog).getByLabelText("Name"));
    await userEvent.type(within(dialog).getByLabelText("Name"), "2027");
    await userEvent.click(within(dialog).getByRole("button", { name: "Anlegen" }));
    await screen.findByText("Gesamt: 0 von 21 Versen gelesen (0 %)");
    await waitFor(() => expect(screen.getByLabelText("Lesedurchgang:")).toHaveValue("8"));
    await userEvent.selectOptions(screen.getByLabelText("Lesedurchgang:"), "7");
    await screen.findByText("Gesamt: 1 von 21 Versen gelesen (4 %)");
    await waitFor(() => expect(verse(1)).toHaveAttribute("aria-pressed", "true"));
  });

  it("suggests finishing a complete read-through", async () => {
    const server = newServer();
    const ticks: [number, number, number][] = [];
    for (const [book, chapters] of [
      [1, [3, 3]],
      [43, [4, 5, 6]],
    ] as const)
      chapters.forEach((total, i) => {
        for (let v = 1; v <= total; v++) ticks.push([book, i + 1, v]);
      });
    const pass = fakePass(server, "Durchgang 1", { active: true, ticks });
    stubReadingServer(server);
    renderPage();
    expect(
      await screen.findByText("Alle Verse sind gelesen. Diesen Lesedurchgang beenden?"),
    ).toBeInTheDocument();
    expect(await screen.findByRole("button", { name: "Alles gelesen" })).toBeDisabled();
    expect(pass.finishedAt).toBeUndefined();
  });

  it("marks nothing when the browser cancels a drag", async () => {
    const server = newServer();
    fakePass(server, "Durchgang 1", { active: true });
    stubReadingServer(server);
    renderPage("/reading?book=43&chapter=2");
    await screen.findByRole("group", { name: "Verse von Johannes 2" });
    await waitFor(() => expect(verse(1)).toBeEnabled());
    fireEvent.pointerDown(verse(1), { button: 0, pointerId: 1 });
    fireEvent.pointerCancel(verse(1), { pointerId: 1 });
    expect(server.puts).toHaveLength(0);
  });
});
