import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { SeedJob } from "@/lib/maintainer/seedJobs";
import { printLayoutKeys } from "@/lib/printLayouts/api";
import { json, me, stubApi } from "@/test/authHelpers";
import { SeedImportsPage } from "./SeedImportsPage";

beforeEach(() => i18n.changeLanguage("de"));
afterEach(() => vi.unstubAllGlobals());

function renderPage() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  const invalidate = vi.spyOn(client, "invalidateQueries");
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <AuthProvider>
          <SeedImportsPage />
        </AuthProvider>
      </MemoryRouter>
    </QueryClientProvider>,
  );
  const refreshed = () =>
    invalidate.mock.calls.some(([filter]) => filter?.queryKey === printLayoutKeys.all);
  return { refreshed };
}

const job: SeedJob = {
  id: "p1",
  operation: "printLayoutsImport",
  kind: "printLayouts",
  status: "succeeded",
  startedAt: "2026-12-25T10:00:00Z",
  log: [],
  result: {
    steps: [
      {
        kind: "printLayouts",
        action: "import",
        counts: {
          editionsInserted: 1,
          editionsUnchanged: 2,
          pagesInserted: 7,
          pagesUpdated: 4,
          pagesDeleted: 0,
          skipped: 1,
          conflicts: 1,
          removedHere: 1,
        },
        lists: {
          skippedRows: { total: 1, items: ["Pocket page 9: unknown word"] },
          conflicts: { total: 1, items: ["Pocket page 3: changed here, the file differs; kept"] },
          removedHere: { total: 1, items: ["Pocket page 5: cleared here; left empty"] },
        },
        reportFiles: [],
      },
    ],
  },
};

function stub(extra: Record<string, () => Response> = {}) {
  let current: { imports: never[]; job?: SeedJob } = { imports: [] };
  return stubApi({
    "GET /auth/me": () => json({ ...me, roles: ["maintainer"] }),
    "GET /maintainer/seed/status": () => json(current),
    "POST /maintainer/print-layouts/import": () => {
      current = { imports: [], job };
      return json(job, 202);
    },
    ...extra,
  });
}

const posted = (fetchMock: ReturnType<typeof stubApi>) =>
  fetchMock.mock.calls
    .filter(([, init]) => init?.method === "POST")
    .map(([url, init]) => [String(url), JSON.parse(String(init?.body))]);
const card = async () => within(await screen.findByRole("region", { name: "Druckausgaben" }));
const run = async () =>
  userEvent.click((await card()).getByRole("button", { name: "Druckausgaben importieren" }));

describe("SeedImportsPage printed editions card (0040.14f)", () => {
  it("imports, shows counts, skipped rows and conflicts, and refreshes the editions", async () => {
    const fetchMock = stub();
    const { refreshed } = renderPage();
    expect((await card()).getByText(/geändert wurde .* bleibt und wird aufgelistet/)).toBeVisible();
    expect(refreshed()).toBe(false);
    await run();

    expect(await screen.findByText("Seiten geändert")).toBeInTheDocument();
    expect(screen.getByText("Seiten neu")).toBeInTheDocument();
    expect(screen.getByText("Übersprungen (1)")).toBeInTheDocument();
    expect(screen.getByText("Hier geändert und behalten (1)")).toBeInTheDocument();
    expect(screen.getByText("Hier entfernt, nicht wieder angelegt")).toBeInTheDocument();
    expect(
      screen.getByText("Hier geleert oder gelöscht, nicht wieder angelegt (1)"),
    ).toBeInTheDocument();
    expect(screen.getByText("Pocket page 5: cleared here; left empty")).toBeInTheDocument();
    expect(posted(fetchMock)).toEqual([
      ["/api/maintainer/print-layouts/import", { mirror: false }],
    ]);
    await waitFor(() => expect(refreshed()).toBe(true));
  });

  it("with Exakt wie Datei confirms the numbers of editions and pages first", async () => {
    const fetchMock = stub({
      "GET /maintainer/print-layouts/import/preview": () =>
        json({ wouldDeleteEditions: 1, wouldDeletePages: 12, fileEditions: 2, filePages: 40 }),
    });
    renderPage();
    await userEvent.click((await card()).getByRole("checkbox", { name: "Exakt wie Datei" }));
    await run();

    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText("1 Ausgabe wird gelöscht.")).toBeInTheDocument();
    expect(within(dialog).getByText("12 Seiten verlieren ihre Daten.")).toBeInTheDocument();
    expect(within(dialog).getByText("In den Dateien: Ausgaben 2, Seiten 40.")).toBeInTheDocument();
    expect(posted(fetchMock)).toEqual([]);

    await userEvent.click(within(dialog).getByRole("button", { name: "Importieren" }));
    await waitFor(() =>
      expect(posted(fetchMock)).toEqual([
        ["/api/maintainer/print-layouts/import", { mirror: true }],
      ]),
    );
  });

  it("starts nothing on cancel and says when the files are missing", async () => {
    const fetchMock = stub({
      "GET /maintainer/print-layouts/import/preview": () =>
        json({ wouldDeleteEditions: 0, wouldDeletePages: 0 }),
    });
    renderPage();
    await userEvent.click((await card()).getByRole("checkbox", { name: "Exakt wie Datei" }));
    await run();
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText(/Seed-Dateien .* fehlen/)).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole("button", { name: "Abbrechen" }));
    expect(posted(fetchMock)).toEqual([]);
  });

  it.each([
    [409, i18n.getFixedT("de")("maintainer.seedJobs.busy")],
    [422, "Der Ordner assets ist von hier aus nicht erreichbar."],
  ])("explains a %i", async (status, text) => {
    stub({ "POST /maintainer/print-layouts/import": () => json({}, status) });
    renderPage();
    await run();
    expect(await (await card()).findByRole("alert")).toHaveTextContent(text);
  });
});
