import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { ToastProvider } from "@/components/Toast";
import { ApiError } from "@/lib/api";
import { libraryApi } from "@/lib/library/api";
import type { Author, Book, Counted, MergePreview, Publisher } from "@/lib/library/types";
import { EditLibraryPage } from "./EditLibraryPage";

const auth = vi.hoisted(() => ({
  status: "authenticated" as string,
  user: { userId: 1, roles: ["Maintainer"] } as { userId: number; roles: string[] } | null,
}));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

/** The names `authorName` was asked for: one per render of a row or option. */
const rendered = vi.hoisted(() => ({ names: [] as string[] }));
vi.mock("@/lib/library/form", async (original) => {
  const module = await original<typeof import("@/lib/library/form")>();
  const authorName = (author: Parameters<typeof module.authorName>[0]) => {
    rendered.names.push(author.lastName);
    return module.authorName(author);
  };
  return {
    ...module,
    authorName,
    authorEntry: (author: Author) => ({
      id: author.id,
      label: authorName(author),
      detail: author.note,
    }),
  };
});

const newton: Counted<Author> = {
  id: 1,
  lastName: "Newton",
  firstName: "John",
  bookCount: 2,
  canEdit: true,
};
const owen: Counted<Author> = {
  id: 2,
  lastName: "Owen",
  firstName: "John",
  note: "1616–1683",
  bookCount: 0,
  canEdit: true,
};
const banner: Counted<Publisher> = {
  id: 5,
  name: "Banner",
  place: "Edinburgh",
  bookCount: 1,
  canEdit: true,
};
const book = (id: number, title: string): Book => ({
  id,
  title,
  authors: [{ id: 1, lastName: "Newton", firstName: "John" }],
  firstPage: 1,
  lastPage: 100 + id,
  isbns: [],
  canEdit: true,
});

const conflict = (code: string, existingId?: number) =>
  new ApiError(409, "Conflict", JSON.stringify({ code, existingId }));

const spies = () => ({
  allAuthors: vi
    .spyOn(libraryApi, "allAuthors")
    .mockResolvedValue({ authors: [newton, owen], total: 2, page: 1, pageSize: 50 }),
  allPublishers: vi
    .spyOn(libraryApi, "allPublishers")
    .mockResolvedValue({ publishers: [banner], total: 1, page: 1, pageSize: 50 }),
  books: vi.spyOn(libraryApi, "books").mockResolvedValue({
    books: [book(7, "Dogmatik"), book(8, "Ethik")],
    total: 2,
    page: 1,
    pageSize: 50,
  }),
  authors: vi.spyOn(libraryApi, "authors").mockResolvedValue([newton, owen]),
  updateAuthor: vi.spyOn(libraryApi, "updateAuthor"),
  deleteName: vi.spyOn(libraryApi, "deleteName").mockResolvedValue(undefined),
  mergePreview: vi.spyOn(libraryApi, "mergePreview").mockResolvedValue({ books: 2 }),
  merge: vi.spyOn(libraryApi, "merge").mockResolvedValue({}),
});
let api: ReturnType<typeof spies>;

beforeEach(() => {
  auth.status = "authenticated";
  auth.user = { userId: 1, roles: ["Maintainer"] };
  rendered.names = [];
  api = spies();
});
afterEach(() => vi.restoreAllMocks());

function show(url = "/edit/library") {
  const router = createMemoryRouter(
    [
      { path: "/edit/library", element: <EditLibraryPage /> },
      { path: "/login", element: <p>Anmeldeseite</p> },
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

const button = (name: string | RegExp) => screen.getByRole("button", { name });
const dialog = () => within(screen.getByRole("dialog"));

/** Opens the merge of Newton and picks Owen. */
async function mergeNewtonWithOwen(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole("button", { name: "Zusammenführen: Newton, John" }));
  await user.click(dialog().getByRole("textbox", { name: "Zusammenführen mit" }));
  await user.click(await screen.findByRole("option", { name: /Owen/ }));
}
const confirm = () => dialog().getByRole("button", { name: "Autoren zusammenführen" });

describe("EditLibraryPage", () => {
  it("lists authors with their number of books and offers deletion only for unused ones", async () => {
    show();
    expect(await screen.findByText("Newton, John")).toBeInTheDocument();
    expect(screen.getByText("2 Bücher")).toBeInTheDocument();
    expect(screen.getByText("1616–1683 · 0 Bücher")).toBeInTheDocument();
    expect(button("Löschen: Owen, John")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Löschen: Newton, John" })).toBeNull();
  });

  it("keeps tab, search and page in the URL", async () => {
    const { router, user } = show("/edit/library?page=2&q=ban&tab=publishers");
    expect(await screen.findByText("Banner")).toBeInTheDocument();
    expect(screen.getByText("Edinburgh · 1 Buch")).toBeInTheDocument();
    expect(api.allPublishers).toHaveBeenCalledWith("ban", 2, expect.anything());

    await user.click(screen.getByRole("tab", { name: "Bücher" }));
    expect(router.state.location.search).toBe("?tab=books");
    expect(await screen.findByRole("link", { name: "Dogmatik" })).toHaveAttribute(
      "href",
      "/books/7",
    );
    expect(screen.getByRole("link", { name: "Bearbeiten: Ethik" })).toHaveAttribute(
      "href",
      "/books/8/edit",
    );
    await user.type(screen.getByRole("searchbox", { name: "Bücher suchen" }), "eth");
    await waitFor(() => expect(router.state.location.search).toBe("?tab=books&q=eth"));
  });

  it("corrects an author", async () => {
    api.updateAuthor.mockResolvedValue(newton);
    const { user } = show();
    await user.click(await screen.findByRole("button", { name: "Korrigieren: Newton, John" }));
    const first = dialog().getByRole("textbox", { name: "Vorname (optional)" });
    await user.clear(first);
    await user.type(first, "Jon");
    await user.click(dialog().getByRole("button", { name: "Speichern" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(api.updateAuthor).toHaveBeenCalledWith(1, {
      lastName: "Newton",
      firstName: "Jon",
      note: undefined,
    });
    expect(screen.getByText("„Newton, Jon“ gespeichert.")).toBeInTheDocument();
    expect(api.allAuthors).toHaveBeenCalledTimes(2);
  });

  it("offers the merge when the corrected name exists", async () => {
    api.updateAuthor.mockRejectedValue(conflict("authorExists", 2));
    const { user } = show();
    await user.click(await screen.findByRole("button", { name: "Korrigieren: Newton, John" }));
    const last = dialog().getByRole("textbox", { name: "Nachname" });
    await user.clear(last);
    await user.type(last, "Owen");
    await user.click(dialog().getByRole("button", { name: "Speichern" }));
    await user.click(
      await screen.findByRole("button", { name: "Mit „Owen, John“ zusammenführen" }),
    );
    await waitFor(() => expect(confirm()).toBeEnabled());
    expect(api.mergePreview).toHaveBeenCalledWith("authors", 1, 2, expect.anything());
    await user.click(confirm());
    expect(api.merge).toHaveBeenCalledWith("authors", 1, 2);
  });

  it("deletes an unused author", async () => {
    const { user } = show();
    await user.click(await screen.findByRole("button", { name: "Löschen: Owen, John" }));
    await user.click(dialog().getByRole("button", { name: "Löschen" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(api.deleteName).toHaveBeenCalledWith("authors", 2);
    expect(screen.getByText("„Owen, John“ gelöscht.")).toBeInTheDocument();
  });

  it("explains an entry that got into use meanwhile", async () => {
    api.deleteName.mockRejectedValue(conflict("inUse"));
    const { user } = show();
    await user.click(await screen.findByRole("button", { name: "Löschen: Owen, John" }));
    await user.click(dialog().getByRole("button", { name: "Löschen" }));
    expect(await dialog().findByRole("alert")).toHaveTextContent("gehört zu einem Buch");
    expect(dialog().queryByRole("button", { name: "Löschen" })).toBeNull();
  });

  it("shows what disappears and remains, merges and reloads", async () => {
    const { user } = show();
    await user.click(await screen.findByRole("button", { name: "Zusammenführen: Newton, John" }));
    expect(confirm()).toBeDisabled();
    expect(api.mergePreview).not.toHaveBeenCalled();
    await user.click(dialog().getByRole("textbox", { name: "Zusammenführen mit" }));
    // the entry itself is no partner
    expect(screen.queryByRole("option", { name: /Newton/ })).toBeNull();
    await user.click(await screen.findByRole("option", { name: /Owen/ }));

    expect(await dialog().findByText("2 Bücher wandern zum bleibenden Eintrag.")).toBeVisible();
    expect(dialog().getByText("Verschwindet").nextSibling).toHaveTextContent("Newton, John");
    expect(dialog().getByText("Bleibt bestehen").nextSibling).toHaveTextContent(
      "Owen, John (1616–1683)",
    );
    expect(dialog().getByText("Das lässt sich nicht rückgängig machen.")).toBeVisible();
    expect(confirm()).not.toHaveFocus();

    await user.click(confirm());
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(api.merge).toHaveBeenCalledWith("authors", 1, 2);
    expect(
      screen.getByText("„Newton, John“ wurde in „Owen, John“ zusammengeführt."),
    ).toBeInTheDocument();
    expect(api.allAuthors).toHaveBeenCalledTimes(2);
  });

  it("swaps the two entries", async () => {
    const { user } = show();
    await mergeNewtonWithOwen(user);
    await user.click(dialog().getByRole("button", { name: "Tauschen" }));
    expect(dialog().getByText("Verschwindet").nextSibling).toHaveTextContent("Owen");
    await waitFor(() => expect(confirm()).toBeEnabled());
    expect(api.mergePreview).toHaveBeenLastCalledWith("authors", 2, 1, expect.anything());
    await user.click(confirm());
    expect(api.merge).toHaveBeenCalledWith("authors", 2, 1);
  });

  it("blocks the confirmation while the preview loads and while the merge runs", async () => {
    let answer: (value: MergePreview) => void = () => {};
    api.mergePreview.mockReturnValue(
      new Promise((resolve) => {
        answer = resolve;
      }),
    );
    api.merge.mockReturnValue(new Promise(() => {}));
    const { user } = show();
    await mergeNewtonWithOwen(user);
    expect(dialog().getByText("Wird geprüft …")).toBeVisible();
    expect(confirm()).toBeDisabled();
    answer({ books: 1 });
    await waitFor(() => expect(confirm()).toBeEnabled());
    await user.click(confirm());
    expect(confirm()).toBeDisabled();
    expect(dialog().getByRole("button", { name: "Abbrechen" })).toBeDisabled();
  });

  it.each([
    ["pagesDiffer", "verschiedene Ausgaben"],
    ["bothReading", "Jemand liest gerade beide Bücher"],
  ])("explains the refusal %s of two books", async (code, words) => {
    api.mergePreview.mockResolvedValue({ readings: 1, isbns: 0, code });
    const { user } = show("/edit/library?tab=books");
    await user.click(await screen.findByRole("button", { name: "Zusammenführen: Dogmatik" }));
    await user.click(dialog().getByRole("textbox", { name: "Zusammenführen mit" }));
    await user.click(await screen.findByRole("option", { name: /Ethik/ }));
    expect(await dialog().findByRole("alert")).toHaveTextContent(words);
    expect(dialog().getByRole("button", { name: "Bücher zusammenführen" })).toBeDisabled();
  });

  it("names the readings and ISBNs that move with a book, and explains a late refusal", async () => {
    api.mergePreview.mockResolvedValue({ readings: 1, isbns: 2, notes: 2 });
    api.merge.mockRejectedValue(conflict("bothReading"));
    const { user } = show("/edit/library?tab=books");
    await user.click(await screen.findByRole("button", { name: "Zusammenführen: Dogmatik" }));
    await user.click(dialog().getByRole("textbox", { name: "Zusammenführen mit" }));
    await user.click(await screen.findByRole("option", { name: /Ethik/ }));
    expect(await dialog().findByText("1 Lektüre")).toBeVisible();
    expect(dialog().getByText("2 Notizen")).toBeVisible();
    expect(dialog().getByText("2 ISBN")).toBeVisible();
    await user.click(dialog().getByRole("button", { name: "Bücher zusammenführen" }));
    expect(await dialog().findByRole("alert")).toHaveTextContent("liest gerade beide");
  });

  it("does not render the other rows again for a dialog or a typed search", async () => {
    const { user } = show();
    await screen.findByText("Newton, John");
    rendered.names = [];
    await user.type(screen.getByRole("searchbox", { name: "Autoren suchen" }), "ow");
    expect(rendered.names).toEqual([]);
    await waitFor(() => expect(api.allAuthors).toHaveBeenCalledTimes(2));
    rendered.names = [];
    await user.click(button("Korrigieren: Newton, John"));
    await user.type(dialog().getByRole("textbox", { name: "Nachname" }), "s");
    expect(rendered.names).not.toContain("Owen");
  });

  it("refuses a plain user", async () => {
    auth.user = { userId: 3, roles: [] };
    show();
    expect(screen.getByRole("alert")).toBeInTheDocument();
    expect(api.allAuthors).not.toHaveBeenCalled();
  });

  it("sends an anonymous visitor to the login", () => {
    auth.status = "anonymous";
    auth.user = null;
    show();
    expect(screen.getByText("Anmeldeseite")).toBeInTheDocument();
  });
});
