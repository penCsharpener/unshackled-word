import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { ToastProvider } from "@/components/Toast";
import { ApiError } from "@/lib/api";
import { libraryApi } from "@/lib/library/api";
import type { Book } from "@/lib/library/types";
import { readingsApi } from "@/lib/readings/api";
import { EditBookPage } from "./EditBookPage";
import { LibraryBookPage } from "./LibraryBookPage";

const auth = vi.hoisted(() => ({ status: "authenticated", user: { userId: 1 } }));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

const BOOK: Book = {
  id: 7,
  title: "Grundriss der Dogmatik",
  subtitle: "Eine Einführung",
  authors: [{ id: 2, lastName: "Berkhof", firstName: "Louis" }],
  publisher: { id: 3, name: "Banner", place: "London" },
  firstPage: 3,
  lastPage: 412,
  year: 1958,
  edition: "4.",
  description: "Erste Zeile\n<b>zweite</b>",
  isbns: ["9783161484100"],
  canEdit: true,
};

const load = vi.fn();
const remove = vi.fn();
const update = vi.fn();
beforeEach(() => {
  load.mockReset().mockResolvedValue(BOOK);
  remove.mockReset().mockResolvedValue(undefined);
  update.mockReset();
  vi.spyOn(libraryApi, "book").mockImplementation(load);
  vi.spyOn(libraryApi, "deleteBook").mockImplementation(remove);
  vi.spyOn(libraryApi, "updateBook").mockImplementation(update);
  vi.spyOn(libraryApi, "bookByIsbn").mockResolvedValue(null);
  vi.spyOn(libraryApi, "books").mockResolvedValue({ books: [], total: 0, page: 1, pageSize: 50 });
});
afterEach(() => vi.restoreAllMocks());

function show(url = "/books/7") {
  const router = createMemoryRouter(
    [
      { path: "/books", element: <p>Liste</p> },
      { path: "/books/:id", element: <LibraryBookPage /> },
      { path: "/books/:id/edit", element: <EditBookPage /> },
    ],
    { initialEntries: [url] },
  );
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { router, user: userEvent.setup() };
}

const title = (name: string) => screen.findByRole("heading", { level: 1, name });

describe("LibraryBookPage", () => {
  it("shows the data of the book, the description as plain text", async () => {
    show();
    await title(BOOK.title);
    expect(screen.getByText("Eine Einführung")).toBeInTheDocument();
    for (const text of [
      "Banner, London",
      "1958",
      "4.",
      "3 bis 412 (410 Seiten)",
      "9783161484100",
    ]) {
      expect(screen.getByText(text)).toBeInTheDocument();
    }
    const description = screen.getByText(/Erste Zeile/);
    expect(description.textContent).toBe(BOOK.description);
    expect(description).toHaveClass("whitespace-pre-line");
    expect(screen.getByRole("button", { name: "Lesen beginnen" })).toBeInTheDocument();
  });

  it("offers edit and delete only with canEdit", async () => {
    show();
    await title(BOOK.title);
    expect(screen.getByRole("link", { name: "Bearbeiten" })).toHaveAttribute(
      "href",
      "/books/7/edit",
    );
    expect(screen.getByRole("button", { name: "Löschen" })).toBeInTheDocument();
  });

  it("hides edit and delete without canEdit", async () => {
    load.mockResolvedValue({ ...BOOK, canEdit: false });
    show();
    await title(BOOK.title);
    expect(screen.queryByRole("link", { name: "Bearbeiten" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Löschen" })).toBeNull();
  });

  it("deletes after a question that names the book and goes to the library", async () => {
    const { router, user } = show();
    await title(BOOK.title);
    await user.click(screen.getByRole("button", { name: "Löschen" }));
    const dialog = screen.getByRole("dialog");
    expect(dialog).toHaveTextContent("„Grundriss der Dogmatik“ wird");
    expect(remove).not.toHaveBeenCalled();
    await user.click(within(dialog).getByRole("button", { name: "Löschen" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/books"));
    expect(remove).toHaveBeenCalledWith(7);
    expect(load).toHaveBeenCalledTimes(1);
  });

  it("explains that a book in use stays", async () => {
    remove.mockRejectedValue(new ApiError(409, "Conflict", '{"code":"inUse"}'));
    const { router, user } = show();
    await title(BOOK.title);
    await user.click(screen.getByRole("button", { name: "Löschen" }));
    const dialog = screen.getByRole("dialog");
    await user.click(within(dialog).getByRole("button", { name: "Löschen" }));
    expect(await within(dialog).findByText(/kann deshalb nicht gelöscht/)).toBeInTheDocument();
    expect(within(dialog).queryByRole("button", { name: "Löschen" })).toBeNull();
    expect(router.state.location.pathname).toBe("/books/7");
  });

  it.each(["/books/99", "/books/abc", "/books/0", "/books/99999999999", "/books/abc/edit"])(
    "has no book at %s",
    async (url) => {
      load.mockResolvedValue(null);
      show(url);
      expect(await title("Dieses Buch gibt es nicht.")).toBeInTheDocument();
      if (url !== "/books/99") expect(load).not.toHaveBeenCalled();
    },
  );
});

describe("EditBookPage", () => {
  it("refuses somebody who may not change the book", async () => {
    load.mockResolvedValue({ ...BOOK, canEdit: false });
    show("/books/7/edit");
    expect(await screen.findByText(/dürfen nur sein Ersteller/)).toBeInTheDocument();
    expect(screen.queryByRole("textbox")).toBeNull();
  });

  it("saves and shows the book page with the new data", async () => {
    const saved = { ...BOOK, title: "Neuer Titel" };
    update.mockImplementation(async () => {
      load.mockResolvedValue(saved);
      return saved;
    });
    const { router, user } = show("/books/7/edit");
    const field = await screen.findByRole("textbox", { name: "Titel" });
    expect(field).toHaveValue(BOOK.title);
    await user.clear(field);
    await user.type(field, "Neuer Titel");
    await user.click(screen.getByRole("button", { name: "Buch speichern" }));
    expect(await title("Neuer Titel")).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/books/7");
    expect(update).toHaveBeenCalledWith(7, expect.objectContaining({ title: "Neuer Titel" }));
  });

  it("keeps the own reading, which the answer of a save does not name", async () => {
    load.mockResolvedValue({ ...BOOK, reading: { id: 5, state: "open" } });
    // the page asks for the book again: what it shows before that answer counts here
    update.mockImplementation(async () => {
      load.mockReturnValue(new Promise(() => {}));
      return BOOK;
    });
    vi.spyOn(readingsApi, "one").mockReturnValue(new Promise(() => {}));
    vi.spyOn(readingsApi, "list").mockResolvedValue([]);
    const { router, user } = show("/books/7/edit");
    await user.click(await screen.findByRole("button", { name: "Buch speichern" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/books/7"));
    await title(BOOK.title);
    expect(screen.queryByRole("button", { name: "Lesen beginnen" })).toBeNull();
  });

  it("goes back to the book on cancel", async () => {
    const { router, user } = show("/books/7/edit");
    await user.click(await screen.findByRole("button", { name: "Abbrechen" }));
    expect(router.state.location.pathname).toBe("/books/7");
  });
});
