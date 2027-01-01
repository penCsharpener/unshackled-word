import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { libraryApi } from "@/lib/library/api";
import type { Book, BookList } from "@/lib/library/types";
import { LibraryPage } from "./LibraryPage";

const auth = vi.hoisted(() => ({
  status: "authenticated" as string,
  user: { userId: 1 } as { userId: number } | null,
}));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

/** One call per render of a row with one author. */
const rows = vi.hoisted(() => ({ renders: 0 }));
vi.mock("@/lib/library/form", async (original) => {
  const module = await original<typeof import("@/lib/library/form")>();
  return {
    ...module,
    authorName: (author: Parameters<typeof module.authorName>[0]) => {
      rows.renders += 1;
      return module.authorName(author);
    },
  };
});

const book = (id: number, title: string): Book => ({
  id,
  title,
  authors: [{ id: 2, lastName: "Berkhof", firstName: "Louis" }],
  publisher: { id: 3, name: "Banner" },
  year: 1958,
  firstPage: 1,
  lastPage: 412,
  isbns: [],
  canEdit: false,
});
const answer = (books: Book[], total = books.length, page = 1): BookList => ({
  books,
  total,
  page,
  pageSize: 50,
});

const books = vi.fn();
beforeEach(() => {
  auth.status = "authenticated";
  auth.user = { userId: 1 };
  rows.renders = 0;
  books.mockReset();
  books.mockResolvedValue(answer([book(7, "Dogmatik"), book(8, "Ethik")]));
  vi.spyOn(libraryApi, "books").mockImplementation(books);
});
afterEach(() => vi.restoreAllMocks());

function show(url = "/books?tab=library") {
  const router = createMemoryRouter(
    [
      { path: "/books", element: <LibraryPage /> },
      { path: "/login", element: <p>Anmeldeseite</p> },
    ],
    { initialEntries: [url] },
  );
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  return { router, user: userEvent.setup() };
}

const field = () => screen.getByRole("searchbox", { name: "Bibliothek durchsuchen" });

describe("LibraryPage", () => {
  it("lists the books and accepts ?tab=library", async () => {
    show("/books?tab=library");
    const link = await screen.findByRole("link", { name: /Dogmatik/ });
    expect(link).toHaveAttribute("href", "/books/7");
    expect(link).toHaveTextContent("Berkhof, Louis");
    expect(link).toHaveTextContent("Banner · 1958 · 412 Seiten");
    expect(screen.getByRole("link", { name: "Buch hinzufügen" })).toHaveAttribute(
      "href",
      "/books/new",
    );
    expect(screen.getByRole("tab", { name: "Bibliothek" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
  });

  it("asks anonymous visitors to sign in", () => {
    auth.status = "anonymous";
    auth.user = null;
    show();
    expect(screen.getByText("Anmeldeseite")).toBeInTheDocument();
    expect(books).not.toHaveBeenCalled();
  });

  it("takes search and page from the URL", async () => {
    books.mockResolvedValue(answer([book(7, "Dogmatik")], 120, 2));
    show("/books?tab=library&q=dog&page=2");
    await screen.findByRole("link", { name: /Dogmatik/ });
    expect(field()).toHaveValue("dog");
    expect(books).toHaveBeenLastCalledWith("dog", expect.anything(), 2);
  });

  it("writes the search to the URL, starts at page 1 and follows the URL back", async () => {
    books.mockResolvedValue(answer([book(7, "Dogmatik")], 120, 2));
    const { router, user } = show("/books?page=2&tab=library");
    await screen.findByRole("link", { name: /Dogmatik/ });
    await user.type(field(), "ethik");
    await waitFor(() => expect(router.state.location.search).toBe("?tab=library&q=ethik"));
    await waitFor(() => expect(books).toHaveBeenLastCalledWith("ethik", expect.anything(), 1));
    expect(books.mock.calls.map(([query]) => query)).not.toContain("e");
    await router.navigate("/books?tab=library");
    await waitFor(() => expect(field()).toHaveValue(""));
    expect(router.state.location.search).toBe("?tab=library");
  });

  it("pages through the URL", async () => {
    books.mockResolvedValue(answer([book(7, "Dogmatik")], 120));
    const { router, user } = show();
    await user.click(await screen.findByRole("button", { name: "Seite 2" }));
    await waitFor(() => expect(router.state.location.search).toBe("?tab=library&page=2"));
    await waitFor(() => expect(books).toHaveBeenLastCalledWith("", expect.anything(), 2));
  });

  it("goes to the last page from one behind it", async () => {
    books.mockImplementation(async (_query, _signal, page) =>
      answer(page === 2 ? [book(7, "Dogmatik")] : [], 60, page),
    );
    const { router } = show("/books?tab=library&page=9");
    await screen.findByRole("link", { name: /Dogmatik/ });
    expect(router.state.location.search).toBe("?tab=library&page=2");
  });

  it("tells an empty library from a search without a hit", async () => {
    books.mockResolvedValue(answer([]));
    const { user } = show();
    expect(await screen.findByText("Noch keine Bücher")).toBeInTheDocument();
    await user.type(field(), "xyz");
    expect(await screen.findByText(/Kein Buch gefunden/)).toBeInTheDocument();
    expect(screen.queryByText("Noch keine Bücher")).toBeNull();
  });

  it("does not render the rows while the search is typed", async () => {
    const { user } = show();
    await screen.findByRole("link", { name: /Dogmatik/ });
    const before = rows.renders;
    await user.type(field(), "dog");
    expect(field()).toHaveValue("dog");
    expect(rows.renders).toBe(before);
  });
});
