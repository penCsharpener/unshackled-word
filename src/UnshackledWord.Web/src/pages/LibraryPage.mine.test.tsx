import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { ToastProvider } from "@/components/Toast";
import { type BookWithNotes, bookNotesApi } from "@/lib/bookNotes/api";
import { libraryApi } from "@/lib/library/api";
import { studyGoalsApi } from "@/lib/readings/goals";
import type { StudyGoal } from "@/lib/readings/goalTypes";
import { BOOK, fakeReadings, type Start } from "@/test/fakeReadings";
import { LibraryPage } from "./LibraryPage";

const auth = vi.hoisted(() => ({ status: "authenticated", user: { userId: 1 } }));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

/** What the server knows about notes, read when a test renders. */
let notes: () => Promise<BookWithNotes[]> = async () => [];

afterEach(() => {
  notes = async () => [];
  vi.restoreAllMocks();
});

function show(url: string, ...readings: Start[]) {
  const server = fakeReadings({ ...BOOK, lastPage: 310 }, ...readings);
  vi.mocked(bookNotesApi.books).mockImplementation(() => notes());
  vi.spyOn(libraryApi, "books").mockResolvedValue({ books: [], total: 0, page: 1, pageSize: 50 });
  const router = createMemoryRouter([{ path: "/books", element: <LibraryPage /> }], {
    initialEntries: [url],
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
  return { server, router, user: userEvent.setup() };
}

/** A goal that holds the reading with this id. */
const goalWith = (readingId: number) => ({ readings: [{ readingId }] }) as StudyGoal;

describe("LibraryPage, my books", () => {
  it("is the default tab and groups the readings by state", async () => {
    show(
      "/books",
      {},
      {
        state: "finished",
        closedOn: "2027-01-02",
      },
      { state: "abandoned", closedOn: "2026-11-20" },
    );
    expect(await screen.findAllByText("0 von 310 Seiten")).toHaveLength(2);
    expect(screen.getByRole("tab", { name: "Meine Bücher" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent)).toEqual([
      "Angefangen",
      "Gelesen",
      "Aufgegeben",
    ]);
    expect(screen.getByText("gelesen am 2. Januar 2027")).toBeInTheDocument();
    expect(screen.getByText("aufgegeben am 20. November 2026")).toBeInTheDocument();
  });

  it.each([[[]], [[{}]]] as Start[][][])(
    "links to export and import, also without any book (%#)",
    async (readings) => {
      show("/books", ...readings);
      expect(await screen.findByRole("link", { name: "Export und Import" })).toHaveAttribute(
        "href",
        "/books/transfer",
      );
    },
  );

  it("leads to the library from the empty state and keeps search and page in the URL", async () => {
    const { router, user } = show("/books?q=alt&page=2");
    expect(await screen.findByText("Noch keine Bücher")).toBeInTheDocument();
    await user.click(screen.getByRole("link", { name: "Zur Bibliothek" }));
    expect(await screen.findByRole("searchbox")).toBeInTheDocument();
    expect(router.state.location.search).toContain("tab=library");
    await user.click(screen.getByRole("tab", { name: "Meine Bücher" }));
    expect(router.state.location.search).not.toContain("tab=");
  });

  it("shows today's share and an overdue date on the cards", async () => {
    show(
      "/books",
      { numbers: { due: { on: "2999-01-01", pagesPerDay: 25, today: 12, overdueDays: 0 } } },
      { numbers: { due: { on: "2026-01-01", today: 0, overdueDays: 3 } } },
    );
    expect(await screen.findByText("heute 12 von 25 Seiten")).toBeInTheDocument();
    expect(screen.getByText("Seit 3 Tagen fällig")).toBeInTheDocument();
  });

  it("keeps q and page when the tab changes", async () => {
    const { router, user } = show("/books?tab=library&q=alt");
    await user.click(await screen.findByRole("tab", { name: "Meine Bücher" }));
    expect(router.state.location.search).toBe("?q=alt");
  });

  it("removes a reading after a question that names what is lost", async () => {
    const { server, user } = show("/books", {
      dueDate: "2027-03-01",
      entries: [{ id: 1, readOn: "2027-01-04", fromPage: 1, toPage: 20 }],
    });
    await user.click(await screen.findByRole("button", { name: /aus „Meine Bücher“ entfernen/ }));
    const dialog = screen.getByRole("dialog");
    expect(within(dialog).getByText(/20 von 310 Seiten gelesen/)).toBeInTheDocument();
    expect(within(dialog).getByText("dein Termin am 1. März 2027")).toBeInTheDocument();
    expect(server.remove).not.toHaveBeenCalled();
    await user.click(within(dialog).getByRole("button", { name: "Entfernen" }));
    expect(await screen.findByText("Noch keine Bücher")).toBeInTheDocument();
    expect(server.remove).toHaveBeenCalledWith(1);
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it.each<[string, () => Promise<StudyGoal[]>, string]>([
    ["one goal", async () => [goalWith(1)], "der Platz des Buchs in 1 Studienziel"],
    ["two goals", async () => [goalWith(1), goalWith(1)], "der Platz des Buchs in 2 Studienzielen"],
    [
      "unknown goals",
      () => Promise.reject(new Error("down")),
      "Steht das Buch in einem Studienziel, wird es auch dort entfernt.",
    ],
  ])("says that the book leaves its study goals: %s", async (_, list, line) => {
    const { user } = show("/books", {});
    vi.mocked(studyGoalsApi.list).mockImplementation(list);
    await user.click(await screen.findByRole("button", { name: /aus „Meine Bücher“ entfernen/ }));
    expect(await within(screen.getByRole("dialog")).findByText(line)).toBeInTheDocument();
  });

  it("finds a removed book with notes under Nur Notizen", async () => {
    notes = async () => [
      { id: BOOK.id, title: BOOK.title, authors: BOOK.authors, notes: 2 },
      { id: 8, title: "Kleine Psalmenkunde", authors: [], notes: 1 },
    ];
    const { user } = show("/books", {});
    // a book that is kept shows its number on its card, not in the group
    expect(await screen.findByText("2 Notizen")).toBeInTheDocument();
    const group = () =>
      within(
        screen.getByRole("heading", { name: "Nur Notizen" }).closest("section") as HTMLElement,
      );
    expect(group().queryByText(BOOK.title)).not.toBeInTheDocument();
    expect(group().getByText("1 Notiz")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: /entfernen/i }));
    const question = screen.getByRole("dialog");
    expect(within(question).getByText(/deine Notizen dazu bleiben erhalten/)).toBeInTheDocument();
    await user.click(within(question).getByRole("button", { name: "Entfernen" }));
    await waitFor(() => expect(group().getByText(BOOK.title)).toBeInTheDocument());
    expect(group().getByText("2 Notizen")).toBeInTheDocument();
    expect(group().getByRole("link", { name: new RegExp(BOOK.title) })).toHaveAttribute(
      "href",
      "/books/7",
    );
  });

  it("shows no group without notes", async () => {
    show("/books", {});
    await screen.findByText("0 von 310 Seiten");
    expect(screen.queryByRole("heading", { name: "Nur Notizen" })).not.toBeInTheDocument();
  });

  it("offers to load the notes again after a failure", async () => {
    let calls = 0;
    notes = async () => {
      if (++calls === 1) throw new Error("offline");
      return [];
    };
    const { user } = show("/books");
    await user.click(await screen.findByRole("button", { name: "Erneut versuchen" }));
    await waitFor(() => expect(calls).toBe(2));
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("does not mention study goals for a book in none", async () => {
    const { user } = show("/books", {});
    vi.mocked(studyGoalsApi.list).mockResolvedValue([goalWith(99)]);
    await user.click(await screen.findByRole("button", { name: /aus „Meine Bücher“ entfernen/ }));
    await waitFor(() => expect(studyGoalsApi.list).toHaveBeenCalled());
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(screen.getByRole("dialog")).not.toHaveTextContent("Studienziel");
  });
});
