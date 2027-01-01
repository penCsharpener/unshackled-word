import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { ToastProvider } from "@/components/Toast";
import { BOOK, fakeReadings, type Start } from "@/test/fakeReadings";
import { LibraryBookPage } from "./LibraryBookPage";
import { LibraryPage } from "./LibraryPage";

const auth = vi.hoisted(() => ({ status: "authenticated", user: { userId: 1 } }));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

afterEach(() => {
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

/** Which media queries match; a phone matches the narrow width and the coarse pointer. */
function device(...matching: string[]) {
  vi.stubGlobal("matchMedia", (query: string) => ({
    matches: matching.includes(query),
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
}
const phone = () => device("(width < 64rem)", "(pointer: coarse)");

function show(path: string, ...readings: Start[]) {
  const server = fakeReadings({ ...BOOK, canEdit: true }, ...readings);
  const router = createMemoryRouter(
    [
      { path: "/books", element: <LibraryPage /> },
      { path: "/books/:id", element: <LibraryBookPage /> },
    ],
    { initialEntries: [path] },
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
  return { server, user: userEvent.setup() };
}

const headings = async () => {
  await screen.findByRole("heading", { name: "Fortschritt" });
  return screen.getAllByRole("heading", { level: 2 }).map((heading) => heading.textContent);
};
const READ = { id: 1, readOn: "2027-01-04", fromPage: 1, toPage: 20 };

describe("LibraryBookPage on a phone", () => {
  it("goes from Meine Bücher to the form in one tap and gives the focus back after saving", async () => {
    phone();
    const { server, user } = show("/books", { entries: [READ] });
    await user.click(
      await screen.findByRole("link", { name: "Seiten eintragen: „Grundriss der Dogmatik“" }),
    );
    const to = await screen.findByLabelText("Bis Seite");
    await waitFor(() => expect(to).toHaveFocus());
    await user.keyboard("35{Enter}");
    await waitFor(() => expect(server.addEntry).toHaveBeenCalledOnce());
    // out of the field, so that the on-screen keyboard closes
    await waitFor(() => expect(screen.getByRole("button", { name: "Eintragen" })).toHaveFocus());
    expect(to).toHaveValue("");
    expect(screen.getByLabelText("Von Seite")).toHaveValue("36");
  });

  it("shows the form first and the actions of the library entry with its data", async () => {
    phone();
    show("/books/7", { entries: [READ] });
    expect((await headings()).slice(0, 3)).toEqual(["Seiten eintragen", "Fortschritt", "Einträge"]);
    expect(screen.getByLabelText("Bis Seite")).not.toHaveFocus();
    const about = screen.getByRole("heading", { name: "Über das Buch" });
    const edit = screen.getByRole("link", { name: "Bearbeiten" });
    expect(about.compareDocumentPosition(edit)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
  });

  it("shows the progress first once every page is recorded", async () => {
    phone();
    show("/books/7", { entries: [{ ...READ, toPage: 100 }] });
    expect((await headings())[0]).toBe("Fortschritt");
  });

  it("offers no form in the list for a book with every page recorded", async () => {
    phone();
    show("/books", { entries: [{ ...READ, toPage: 100 }] });
    await screen.findByText("Grundriss der Dogmatik");
    expect(screen.queryByRole("link", { name: /Seiten eintragen/ })).not.toBeInTheDocument();
  });

  it("keeps the order of the desktop", async () => {
    device();
    show("/books/7", { entries: [READ] });
    expect((await headings()).slice(0, 3)).toEqual(["Fortschritt", "Seiten eintragen", "Einträge"]);
  });
});
