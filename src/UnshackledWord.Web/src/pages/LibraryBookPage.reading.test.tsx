import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { ToastProvider } from "@/components/Toast";
import { localToday } from "@/lib/readings/rules";
import { BOOK, fakeReadings, refusal, type Start } from "@/test/fakeReadings";
import { LibraryBookPage } from "./LibraryBookPage";

const auth = vi.hoisted(() => ({ status: "authenticated", user: { userId: 1 } }));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

/** Renders of the entry rows and of the progress card, counted by what only they call. */
const renders = vi.hoisted(() => ({ rows: 0, progress: 0 }));
vi.mock("@/lib/readings/format", async (original) => {
  const module = await original<typeof import("@/lib/readings/format")>();
  return {
    ...module,
    rangeLabel: (...args: Parameters<typeof module.rangeLabel>) => {
      renders.rows += 1;
      return module.rangeLabel(...args);
    },
    percent: (...args: Parameters<typeof module.percent>) => {
      renders.progress += 1;
      return module.percent(...args);
    },
  };
});

beforeEach(() => {
  renders.rows = 0;
  renders.progress = 0;
});
afterEach(() => vi.restoreAllMocks());

function show(...readings: Start[]) {
  const server = fakeReadings(BOOK, ...readings);
  const router = createMemoryRouter([{ path: "/books/:id", element: <LibraryBookPage /> }], {
    initialEntries: ["/books/7"],
  });
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { server, user: userEvent.setup() };
}

const button = (name: string) => screen.findByRole("button", { name });
const from = () => screen.findByLabelText<HTMLInputElement>("Von Seite");
const to = () => screen.findByLabelText<HTMLInputElement>("Bis Seite");
const bar = () => screen.getByRole("progressbar");
const pages = (read: number) => waitFor(() => expect(bar()).toHaveAttribute("value", String(read)));
const ONE = { id: 1, readOn: "2027-01-04", fromPage: 1, toPage: 20 };

describe("LibraryBookPage, reading", () => {
  it("starts a book and moves the focus to the end of the range", async () => {
    const { server, user } = show();
    await user.click(await button("Lesen beginnen"));
    await pages(0);
    expect(server.create).toHaveBeenCalledWith({ bookId: 7, state: "open" });
    expect(await from()).toHaveValue("1");
    expect(await to()).toHaveFocus();
    expect(screen.getByText("Angefangen")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Meine Bücher/ })).toHaveAttribute("href", "/books");
  });

  it("records ranges by keyboard, offers the next page and brings a deleted entry back", async () => {
    const { server, user } = show({});
    await user.type(await from(), "{Tab}20{Enter}");
    // "Von" was prefilled with 1
    await pages(20);
    expect(server.addEntry).toHaveBeenLastCalledWith(1, {
      fromPage: 1,
      toPage: 20,
      readOn: localToday(),
    });
    await waitFor(async () => expect(await from()).toHaveValue("21"));
    expect(await to()).toHaveFocus();
    expect(await to()).toHaveValue("");
    await user.keyboard("50{Enter}");
    await pages(50);
    expect(screen.getByText("50 von 100 Seiten gelesen")).toBeInTheDocument();
    expect(screen.getByText("50 %")).toBeInTheDocument();
    expect(screen.getByText(/\(heute\)/)).toBeInTheDocument();
    expect(screen.getByText("50 neue Seiten")).toBeInTheDocument();

    await user.click(await button("Seiten 21 bis 50 löschen"));
    await pages(20);
    const undo = await button("Rückgängig");
    expect(undo).toHaveFocus();
    await user.click(undo);
    await pages(50);
    expect(server.addEntry).toHaveBeenLastCalledWith(1, {
      fromPage: 21,
      toPage: 50,
      readOn: localToday(),
    });
    await waitFor(async () => expect(await button("Seiten 21 bis 50 ändern")).toHaveFocus());
  });

  it("changes an entry and records pages read before", async () => {
    const { server, user } = show({ entries: [ONE] });
    await user.click(await button("Seiten 1 bis 20 ändern"));
    const form = screen.getByRole("form", { name: "Seiten 1 bis 20 ändern" });
    const end = within(form).getByLabelText("Bis Seite");
    await user.clear(end);
    await user.type(end, "30");
    await user.click(within(form).getByRole("checkbox", { name: "Vorher gelesen" }));
    expect(within(form).getByLabelText("Datum")).toBeDisabled();
    await user.click(within(form).getByRole("button", { name: "Änderung speichern" }));
    await pages(30);
    expect(server.updateEntry).toHaveBeenCalledWith(1, 1, {
      fromPage: 1,
      toPage: 30,
      before: true,
    });
    expect(screen.getByText("ohne Datum")).toBeInTheDocument();
    await waitFor(async () => expect(await button("Seiten 1 bis 30 ändern")).toHaveFocus());
  });

  it("records on the new day when the page stays open past midnight", async () => {
    const { server, user } = show({});
    await to();
    vi.useFakeTimers({ toFake: ["Date"], now: new Date(Date.now() + 86_400_000) });
    try {
      await user.type(await to(), "20{Enter}");
      await pages(20);
      expect(server.addEntry).toHaveBeenLastCalledWith(
        1,
        expect.objectContaining({ readOn: localToday() }),
      );
    } finally {
      vi.useRealTimers();
    }
  });

  it("shows the errors at the fields and sends nothing", async () => {
    const { server, user } = show({ entries: [ONE] });
    await user.type(await to(), "5{Enter}");
    expect(await screen.findByText("Liegt vor der ersten Seite.")).toBeInTheDocument();
    expect(await to()).toHaveAttribute("aria-invalid", "true");
    expect(await to()).toHaveFocus();
    await user.clear(await to());
    await user.type(await to(), "101");
    const date = screen.getByLabelText("Datum");
    await user.clear(date);
    await user.click(await button("Eintragen"));
    expect(screen.getByText("Deine Seiten gehen von 1 bis 100.")).toBeInTheDocument();
    expect(screen.getByText("Bitte ein Datum eingeben.")).toBeInTheDocument();
    expect(server.addEntry).not.toHaveBeenCalled();
  });

  it("shows a refusal of the server at its field", async () => {
    const { server, user } = show({ entries: [ONE] });
    server.addEntry.mockRejectedValueOnce(refusal(400, "readOn"));
    await user.type(await to(), "30{Enter}");
    expect(await screen.findByText("Das Datum liegt in der Zukunft.")).toBeInTheDocument();
    expect(screen.getByLabelText("Datum")).toHaveAttribute("aria-invalid", "true");
    expect(await to()).toHaveValue("30");
  });

  it("marks as read, reopens with the recorded pages and keeps the due date", async () => {
    const { server, user } = show({
      dueDate: "2027-03-01",
      entries: [{ ...ONE, toPage: 50 }],
    });
    await user.click(await button("Als gelesen markieren"));
    await pages(100);
    expect(server.update).toHaveBeenLastCalledWith(1, {
      fromPage: 1,
      toPage: 100,
      dueDate: "2027-03-01",
      state: "finished",
    });
    expect(await button("Wieder öffnen")).toHaveFocus();
    expect(screen.getByText(/Eingetragen sind 50 Seiten/)).toBeInTheDocument();
    // read-only until reopened
    expect(screen.queryByRole("button", { name: /ändern|löschen|Eintragen/ })).toBeNull();
    await user.click(await button("Wieder öffnen"));
    await pages(50);
    expect(await to()).toHaveFocus();
  });

  it("stores one reading for two clicks on mark as read", async () => {
    const { server, user } = show();
    let release = () => {};
    const gate = new Promise<void>((resolve) => {
      release = resolve;
    });
    const create = server.create.getMockImplementation();
    server.create.mockImplementation(async (body) => {
      await gate;
      return create?.(body) as never;
    });
    const mark = await button("Als gelesen markieren");
    await user.dblClick(mark);
    expect(mark).toBeDisabled();
    expect(await button("Lesen beginnen")).toBeDisabled();
    release();
    await pages(100);
    expect(server.create).toHaveBeenCalledTimes(1);
  });

  it("suggests marking as read when all pages are recorded, and never does it alone", async () => {
    const { server, user } = show({ entries: [{ ...ONE, toPage: 100 }] });
    expect(await screen.findByText(/Alle Seiten sind eingetragen/)).toBeInTheDocument();
    expect(screen.getAllByRole("button", { name: "Als gelesen markieren" })).toHaveLength(1);
    expect(server.update).not.toHaveBeenCalled();
    await user.click(await button("Als gelesen markieren"));
    await screen.findByText(/Als gelesen markiert am 7\. Januar 2027/);
  });

  it("gives up, and reads again from zero", async () => {
    const { server, user } = show({ entries: [ONE] });
    await user.click(await button("Aufgeben"));
    expect(await screen.findByText(/Aufgegeben am/)).toBeInTheDocument();
    expect(await button("Wieder öffnen")).toHaveFocus();
    expect(await button("Als gelesen markieren")).toBeInTheDocument();
    await user.click(await button("Nochmal lesen"));
    await pages(0);
    expect(server.store).toHaveLength(2);
    expect(screen.getByText("Noch nichts eingetragen.")).toBeInTheDocument();
  });

  it("changes the own pages and says how the library counts", async () => {
    const { server, user } = show({});
    await user.click(await button("Seiten ändern"));
    const card = screen.getByRole("heading", { name: "Meine Seiten" }).parentElement as HTMLElement;
    const end = within(card).getByLabelText("Bis Seite");
    await user.clear(end);
    await user.type(end, "120{Enter}");
    expect(await screen.findByText("Das Buch hat die Seiten 1 bis 100.")).toBeInTheDocument();
    await user.clear(end);
    await user.type(end, "90{Enter}");
    expect(await screen.findByText("In der Bibliothek: Seiten 1 bis 100")).toBeInTheDocument();
    expect(screen.getByText("0 von 90 Seiten gelesen")).toBeInTheDocument();
    expect(server.update).toHaveBeenCalledWith(1, {
      fromPage: 1,
      toPage: 90,
      dueDate: undefined,
      state: "open",
    });
  });

  it("renders neither the entries nor the progress while a range is typed", async () => {
    const { user } = show({ entries: [ONE] });
    await button("Seiten 1 bis 20 ändern");
    const before = { ...renders };
    await user.type(await to(), "45");
    await user.click(screen.getByRole("checkbox", { name: "Vorher gelesen" }));
    expect(renders).toEqual(before);
  });
});
