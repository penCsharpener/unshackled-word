import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import type { TextFieldProps } from "@/components/TextField";
import { ToastProvider } from "@/components/Toast";
import { ApiError } from "@/lib/api";
import { libraryApi } from "@/lib/library/api";
import { splitName } from "@/lib/library/form";
import type { Book } from "@/lib/library/types";
import { readingsApi } from "@/lib/readings/api";
import type { Reading } from "@/lib/readings/types";
import { BookForm } from "./books/BookForm";

/** Renders per field label. */
const renders = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/TextField", async (original) => {
  const module = await original<typeof import("@/components/TextField")>();
  return {
    TextField: (props: TextFieldProps) => {
      renders.set(props.label, (renders.get(props.label) ?? 0) + 1);
      return <module.TextField {...props} />;
    },
  };
});

const ISBN = "9783161484100";
const BOOK: Book = {
  id: 7,
  title: "Grundriss der Dogmatik",
  authors: [{ id: 2, lastName: "Berkhof", firstName: "Louis" }],
  firstPage: 1,
  lastPage: 412,
  isbns: [ISBN],
  canEdit: false,
};
const onSaved = vi.fn();
const start = vi.fn();

beforeEach(() => {
  start.mockReset().mockResolvedValue({ id: 1 } as Reading);
  vi.spyOn(readingsApi, "create").mockImplementation(start);
  renders.clear();
  onSaved.mockClear();
  vi.spyOn(libraryApi, "bookByIsbn").mockImplementation(async (isbn) =>
    isbn === ISBN ? BOOK : null,
  );
  vi.spyOn(libraryApi, "books").mockResolvedValue({
    books: [BOOK],
    total: 1,
    page: 1,
    pageSize: 50,
  });
  vi.spyOn(libraryApi, "authors").mockResolvedValue([
    { id: 2, lastName: "Berkhof", firstName: "Louis", bookCount: 3, canEdit: false },
  ]);
  vi.spyOn(libraryApi, "publishers").mockResolvedValue([]);
});
afterEach(() => vi.restoreAllMocks());

const show = () => {
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <ToastProvider>
        <MemoryRouter>
          <Routes>
            <Route path="/" element={<BookForm onSaved={onSaved} onCancel={() => {}} />} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return userEvent.setup();
};

type User = ReturnType<typeof userEvent.setup>;
const field = (name: string) => screen.getByLabelText(name, { selector: "input, textarea" });
const save = (user: User) => user.click(screen.getByRole("button", { name: "Buch speichern" }));
const fill = async (user: User) => {
  await user.type(field("Titel"), "Gemeinschaft mit Gott");
  await user.click(field("Autoren"));
  await user.click(await screen.findByRole("option", { name: /Berkhof/ }));
  await user.type(field("Letzte Seite"), "336");
};
const problem = (status: number, body: object) =>
  new ApiError(status, "refused", JSON.stringify(body));

describe("splitName", () => {
  it.each([
    ["John Newton", "Newton", "John"],
    ["Newton, John", "Newton", "John"],
    ["J. I. Packer", "Packer", "J. I."],
    ["Augustinus", "Augustinus", ""],
  ])("reads %s", (text, lastName, firstName) => {
    expect(splitName(text)).toEqual({ lastName, firstName });
  });
});

describe("BookForm", () => {
  it("adds a new book to my books, unless the tick is taken out", async () => {
    vi.spyOn(libraryApi, "createBook").mockResolvedValue(BOOK);
    const user = show();
    const tick = screen.getByRole("checkbox", { name: "Auch zu „Meine Bücher“ hinzufügen" });
    expect(tick).toBeChecked();
    await fill(user);
    await save(user);
    await waitFor(() => expect(onSaved).toHaveBeenCalledWith(BOOK));
    expect(start).toHaveBeenCalledWith({ bookId: BOOK.id });
    start.mockClear();
    onSaved.mockClear();
    await user.click(tick);
    await save(user);
    await waitFor(() => expect(onSaved).toHaveBeenCalled());
    expect(start).not.toHaveBeenCalled();
  });

  it("keeps the saved book and says so when starting fails", async () => {
    vi.spyOn(libraryApi, "createBook").mockResolvedValue(BOOK);
    start.mockRejectedValue(problem(500, {}));
    const user = show();
    await fill(user);
    await save(user);
    expect(await screen.findByText(/wurde gespeichert, konnte aber nicht/)).toBeInTheDocument();
    expect(onSaved).toHaveBeenCalledWith(BOOK);
  });

  it("names the missing fields and focuses the first one", async () => {
    const create = vi.spyOn(libraryApi, "createBook");
    const user = show();
    await save(user);
    expect(screen.getByText("Bitte einen Titel mit höchstens 200 Zeichen eingeben.")).toBeVisible();
    expect(screen.getByText(/mindestens einen und höchstens 20 Autoren/)).toBeVisible();
    expect(screen.getByText(/Bitte die letzte Seite eingeben/)).toBeVisible();
    expect(screen.getByText("Bitte die markierten Angaben prüfen.")).toBeVisible();
    await waitFor(() => expect(field("Titel")).toHaveFocus());
    expect(create).not.toHaveBeenCalled();
  });

  it("refuses a last page before the first", async () => {
    const user = show();
    await fill(user);
    await user.clear(field("Erste Seite"));
    await user.type(field("Erste Seite"), "500");
    await save(user);
    expect(screen.getByText("Die letzte Seite liegt vor der ersten.")).toBeVisible();
    await waitFor(() => expect(field("Letzte Seite")).toHaveFocus());
  });

  it("saves the typed book once", async () => {
    let answer = (_: Book) => {};
    const create = vi
      .spyOn(libraryApi, "createBook")
      .mockImplementation(() => new Promise((resolve) => (answer = resolve)));
    const user = show();
    await fill(user);
    const form = screen.getByRole("button", { name: "Buch speichern" }).closest("form");
    fireEvent.submit(form as HTMLFormElement);
    fireEvent.submit(form as HTMLFormElement);
    await waitFor(() => expect(create).toHaveBeenCalled());
    answer(BOOK);
    await waitFor(() => expect(onSaved).toHaveBeenCalledWith(BOOK));
    expect(create).toHaveBeenCalledTimes(1);
    expect(create).toHaveBeenCalledWith({
      title: "Gemeinschaft mit Gott",
      authorIds: [2],
      firstPage: 1,
      lastPage: 336,
      isbns: [],
    });
  });

  it("links a known ISBN to its book and does not save", async () => {
    const create = vi.spyOn(libraryApi, "createBook");
    const user = show();
    await fill(user);
    await user.type(field("ISBN 1"), "978-3-16-148410-0");
    expect(await screen.findByRole("link", { name: "Zum Buch" })).toHaveAttribute(
      "href",
      "/books/7",
    );
    await save(user);
    await waitFor(() => expect(field("ISBN 1")).toHaveFocus());
    expect(create).not.toHaveBeenCalled();
  });

  it("puts the server's refusal at its ISBN and keeps the input", async () => {
    vi.spyOn(libraryApi, "bookByIsbn").mockResolvedValue(null);
    vi.spyOn(libraryApi, "createBook").mockRejectedValue(
      problem(409, { code: "isbnInUse", isbn: ISBN, book: { id: 7, title: "Grundriss" } }),
    );
    const user = show();
    await fill(user);
    await user.type(field("ISBN 1"), ISBN);
    await save(user);
    expect(
      await screen.findByText("Dieses Buch ist schon in der Bibliothek: Grundriss"),
    ).toBeVisible();
    await waitFor(() => expect(field("ISBN 1")).toHaveFocus());
    expect(field("Titel")).toHaveValue("Gemeinschaft mit Gott");
    expect(onSaved).not.toHaveBeenCalled();
  });

  it("puts a server code at its field and another failure next to the button", async () => {
    const create = vi
      .spyOn(libraryApi, "createBook")
      .mockRejectedValueOnce(problem(400, { code: "edition" }))
      .mockRejectedValueOnce(new ApiError(500, "down"));
    const user = show();
    await fill(user);
    await save(user);
    expect(await screen.findByText("Die Auflage hat höchstens 40 Zeichen.")).toBeVisible();
    await waitFor(() => expect(field("Auflage (optional)")).toHaveFocus());
    await save(user);
    expect(await screen.findByText("Das Buch konnte nicht gespeichert werden.")).toBeVisible();
    expect(create).toHaveBeenCalledTimes(2);
  });

  it("creates an author from the typed name, or picks the existing one", async () => {
    vi.spyOn(libraryApi, "authors").mockResolvedValue([]);
    const createAuthor = vi
      .spyOn(libraryApi, "createAuthor")
      .mockRejectedValue(problem(409, { code: "authorExists", existingId: 5 }));
    const user = show();
    await user.type(field("Autoren"), "John Newton");
    await user.click(await screen.findByRole("option", { name: /neu anlegen/ }));
    expect(field("Nachname")).toHaveValue("Newton");
    expect(field("Vorname (optional)")).toHaveValue("John");

    await save(user);
    expect(screen.getByText("Bitte den neuen Eintrag anlegen oder abbrechen.")).toBeVisible();

    await user.click(field("Nachname"));
    await user.keyboard("{Enter}");
    expect(await screen.findByText(/„Newton, John“ gibt es schon/)).toBeVisible();
    expect(createAuthor).toHaveBeenCalledWith({ lastName: "Newton", firstName: "John" });
    await user.click(screen.getByRole("button", { name: "Vorhandenen Eintrag wählen" }));
    expect(screen.getByRole("button", { name: "Newton, John entfernen" })).toBeVisible();
    expect(screen.queryByRole("group", { name: "Neuen Autor anlegen" })).not.toBeInTheDocument();
  });

  it("hints at a similar title without blocking", async () => {
    const user = show();
    await user.type(field("Titel"), "Grundriss");
    expect(await screen.findByRole("link", { name: "Grundriss der Dogmatik" })).toBeInTheDocument();
  });

  it("leaves pickers and ISBN fields alone while typing elsewhere", async () => {
    const user = show();
    const others = ["Autoren", "Verlag (optional)", "ISBN 1"];
    const before = others.map((label) => renders.get(label));
    await user.type(field("Titel"), "Dogmatik");
    await user.type(field("Kurzbeschreibung (optional)"), "Kurz");
    expect(others.map((label) => renders.get(label))).toEqual(before);
  });
});
