import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { SeedJob } from "@/lib/maintainer/seedJobs";
import { json, me, stubApi } from "@/test/authHelpers";
import { SeedImportsPage } from "./SeedImportsPage";

beforeEach(() => i18n.changeLanguage("de"));
afterEach(() => vi.unstubAllGlobals());

function renderPage() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <AuthProvider>
          <SeedImportsPage />
        </AuthProvider>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const preview = {
  kind: "composition",
  action: "preview",
  counts: {
    inserted: 12,
    updated: 3,
    unchanged: 400,
    keptHuman: 2,
    proposalsInserted: 5,
    proposalsKept: 4,
    skipped: 0,
    unknownKeys: 1,
  },
  lists: {},
  reportFiles: [],
};

const importJob: SeedJob = {
  id: "c1",
  operation: "compositionSeedImport",
  kind: "composition",
  status: "succeeded",
  startedAt: "2026-12-06T10:00:00Z",
  log: [],
  result: {
    steps: [
      {
        kind: "composition",
        action: "import",
        counts: {
          inserted: 12,
          updated: 3,
          unchanged: 400,
          keptHuman: 2,
          skipped: 0,
          unknownKeys: 1,
        },
        lists: {},
        reportFiles: [],
      },
    ],
  },
};

const card = () => screen.getByRole("region", { name: "Wortbildung" });

describe("SeedImportsPage Wortbildung card (0034.14f)", () => {
  it("shows the preview counts before importing and imports with one click", async () => {
    let current: { imports: never[]; job?: SeedJob } = { imports: [] };
    const fetchMock = stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["maintainer"] }),
      "GET /maintainer/seed/status": () => json(current),
      "GET /maintainer/notes/files": () => json([]),
      "GET /maintainer/composition/seed/import/preview": () => json(preview),
      "POST /maintainer/composition/seed/import": () => {
        current = { imports: [], job: importJob };
        return json(importJob, 202);
      },
    });
    renderPage();
    await screen.findByRole("heading", { name: "Wortbildung" });

    expect(
      await within(card()).findByText(
        "Vorschau: 12 neu, 3 geändert, 400 unverändert, 2 manuell behalten, 0 höherwertig behalten, 5 Vorschläge neu, 4 Vorschläge nicht übernommen, 1 Schlüssel nicht im Lexikon.",
      ),
    ).toBeInTheDocument();
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === "POST")).toBe(false);

    await userEvent.click(within(card()).getByRole("button", { name: "Wortbildung importieren" }));
    await waitFor(() =>
      expect(
        fetchMock.mock.calls.filter(
          ([url, init]) => url.endsWith("/composition/seed/import") && init?.method === "POST",
        ),
      ).toHaveLength(1),
    );
    // the report of the job shows the new counts in the job panel
    expect(await screen.findByText("manuell behalten")).toBeInTheDocument();
    expect(screen.getByText("Schlüssel nicht im Lexikon")).toBeInTheDocument();
  });

  it("says so when there are no seed files and offers the export", async () => {
    const fetchMock = stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["maintainer"] }),
      "GET /maintainer/seed/status": () => json({ imports: [] }),
      "GET /maintainer/notes/files": () => json([]),
      "GET /maintainer/composition/seed/import/preview": () =>
        json({
          kind: "composition",
          action: "import",
          skipped: true,
          reason: "noSeed",
          counts: {},
          lists: {},
          reportFiles: [],
        }),
      "POST /maintainer/composition/seed/export": () =>
        json({ ...importJob, operation: "compositionSeedExport" }, 202),
    });
    renderPage();
    expect(
      await within(await screen.findByRole("region", { name: "Wortbildung" })).findByText(
        "Im Seed-Ordner liegen keine Wortbildungs-Dateien.",
      ),
    ).toBeInTheDocument();
    await userEvent.click(within(card()).getByRole("button", { name: "Wortbildung exportieren" }));
    await waitFor(() =>
      expect(
        fetchMock.mock.calls.some(
          ([url, init]) => url.endsWith("/composition/seed/export") && init?.method === "POST",
        ),
      ).toBe(true),
    );
  });

  it("shows a failed preview as a hint", async () => {
    stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["maintainer"] }),
      "GET /maintainer/seed/status": () => json({ imports: [] }),
      "GET /maintainer/notes/files": () => json([]),
    });
    renderPage();
    expect(
      await within(await screen.findByRole("region", { name: "Wortbildung" })).findByText(
        "Die Vorschau konnte nicht geladen werden.",
      ),
    ).toBeInTheDocument();
  });
});
