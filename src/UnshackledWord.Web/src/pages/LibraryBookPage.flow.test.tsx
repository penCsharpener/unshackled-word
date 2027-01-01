import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, expect, it, vi } from "vitest";
import "@/i18n";
import { ToastProvider } from "@/components/Toast";
import { BOOK, fakeReadings } from "@/test/fakeReadings";
import { LibraryBookPage } from "./LibraryBookPage";
import { LibraryPage } from "./LibraryPage";

const auth = vi.hoisted(() => ({ status: "authenticated", user: { userId: 1 } }));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

afterEach(() => vi.restoreAllMocks());

it("starts a book of 336 pages, ends it at 310 and lists it with 0 of 310 pages", async () => {
  const server = fakeReadings({ ...BOOK, lastPage: 336 });
  const router = createMemoryRouter(
    [
      { path: "/books", element: <LibraryPage /> },
      { path: "/books/:id", element: <LibraryBookPage /> },
    ],
    { initialEntries: ["/books/7"] },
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
  const user = userEvent.setup();
  await user.click(await screen.findByRole("button", { name: "Lesen beginnen" }));
  await user.click(await screen.findByRole("button", { name: "Seiten ändern" }));
  const end = screen.getAllByLabelText("Bis Seite").at(-1) as HTMLElement;
  await user.clear(end);
  await user.type(end, "310{Enter}");
  expect(await screen.findByText("0 von 310 Seiten gelesen")).toBeInTheDocument();
  expect(server.update).toHaveBeenCalledWith(1, expect.objectContaining({ toPage: 310 }));
  await user.click(screen.getByRole("link", { name: /Meine Bücher/ }));
  expect(await screen.findByText("0 von 310 Seiten")).toBeInTheDocument();
});
