import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { ToastProvider } from "@/components/Toast";
import { SKIPPED_DAYS_KEY, setCountSkippedDays } from "@/lib/readings/skippedDays";
import { BOOK, fakeReadings, type Start } from "@/test/fakeReadings";
import { LibraryBookPage } from "./LibraryBookPage";

const auth = vi.hoisted(() => ({ status: "authenticated", user: { userId: 1 } }));
vi.mock("@/lib/auth/AuthContext", () => ({ useAuth: () => auth }));

/** Renders of the entry rows, counted by what only they call. */
const renders = vi.hoisted(() => ({ rows: 0 }));
vi.mock("@/lib/readings/format", async (original) => {
  const module = await original<typeof import("@/lib/readings/format")>();
  return {
    ...module,
    rangeLabel: (...args: Parameters<typeof module.rangeLabel>) => {
      renders.rows += 1;
      return module.rangeLabel(...args);
    },
  };
});

afterEach(() => {
  vi.restoreAllMocks();
  setCountSkippedDays(true);
  localStorage.removeItem(SKIPPED_DAYS_KEY);
});

function show(reading: Start) {
  const server = fakeReadings(BOOK, reading);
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
const ENTRY = { id: 1, readOn: "2027-01-04", fromPage: 1, toPage: 20 };

describe("LibraryBookPage, numbers", () => {
  it("sets, changes and removes the due date", async () => {
    const { server, user } = show({ entries: [ENTRY] });
    expect(await screen.findByText("Kein Termin")).toBeInTheDocument();
    await user.click(await button("Termin setzen"));
    const before = renders.rows;
    const field = screen.getByLabelText("Termin");
    await user.type(field, "2000-01-01");
    await user.click(await button("Termin speichern"));
    expect(screen.getByText("Das Datum liegt in der Vergangenheit.")).toBeInTheDocument();
    await user.clear(field);
    await user.type(field, "2999-01-01");
    // typing renders no entry again
    expect(renders.rows).toBe(before);
    await user.click(await button("Termin speichern"));
    expect(server.update).toHaveBeenLastCalledWith(1, {
      fromPage: 1,
      toPage: 100,
      state: "open",
      dueDate: "2999-01-01",
    });
    await waitFor(async () => expect(await button("Termin ändern")).toHaveFocus());

    await user.click(await button("Termin ändern"));
    await user.click(await button("Termin entfernen"));
    expect(server.update).toHaveBeenLastCalledWith(1, {
      fromPage: 1,
      toPage: 100,
      state: "open",
      dueDate: undefined,
    });
    expect(await button("Termin setzen")).toBeInTheDocument();
  });

  it("switches the forecast without rendering the entries, and says what two days lack", async () => {
    const { user } = show({
      entries: [ENTRY],
      numbers: {
        readingDays: 2,
        noForecast: "tooFewReadingDays",
        perCalendarDay: { pages: 5 },
        perReadingDay: { pages: 10 },
      },
    });
    expect(await screen.findByText(/bisher sind es zwei/)).toBeInTheDocument();
    expect(screen.getByText("pro Kalendertag")).toBeInTheDocument();
    const before = renders.rows;
    await user.click(screen.getByRole("switch", { name: "Ausgelassene Tage mitzählen" }));
    expect(screen.getByText("pro Lesetag")).toBeInTheDocument();
    expect(renders.rows).toBe(before);
  });
});
