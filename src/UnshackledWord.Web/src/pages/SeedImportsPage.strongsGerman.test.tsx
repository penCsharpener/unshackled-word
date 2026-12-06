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
  kind: "strongs-german",
  action: "preview",
  counts: {
    inserted: 7,
    updated: 1,
    unchanged: 30,
    keptHuman: 2,
    proposalsInserted: 4,
    proposalsKept: 3,
    skipped: 0,
    unknownKeys: 1,
  },
  lists: {},
  reportFiles: [],
};

const exportJob: SeedJob = {
  id: "s1",
  operation: "strongsGermanSeedExport",
  kind: "strongs-german",
  status: "running",
  startedAt: "2026-12-06T10:00:00Z",
  log: [],
};

const card = () => screen.getByRole("region", { name: "Strong-Beschreibungen (Deutsch)" });

describe("SeedImportsPage card Strong-Beschreibungen (0036.3)", () => {
  it("shows the preview counts and imports with one click", async () => {
    let current: { imports: never[]; job?: SeedJob } = { imports: [] };
    const importJob: SeedJob = { ...exportJob, operation: "strongsGermanSeedImport" };
    const fetchMock = stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["maintainer"] }),
      "GET /maintainer/seed/status": () => json(current),
      "GET /maintainer/notes/files": () => json([]),
      "GET /maintainer/strongs-german/seed/import/preview": () => json(preview),
      "POST /maintainer/strongs-german/seed/import": () => {
        current = { imports: [], job: importJob };
        return json(importJob, 202);
      },
      "POST /maintainer/strongs-german/seed/export": () => json(exportJob, 202),
    });
    renderPage();
    await screen.findByRole("heading", { name: "Strong-Beschreibungen (Deutsch)" });

    expect(
      await within(card()).findByText(
        "Vorschau: 7 neu, 1 geändert, 30 unverändert, 2 manuell behalten, 4 Vorschläge neu, 3 Vorschläge nicht übernommen, 1 Schlüssel ohne englische Quelle.",
      ),
    ).toBeInTheDocument();
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === "POST")).toBe(false);

    await userEvent.click(within(card()).getByRole("button", { name: "Strong-Texte importieren" }));
    await waitFor(() =>
      expect(
        fetchMock.mock.calls.filter(
          ([url, init]) =>
            String(url).endsWith("/strongs-german/seed/import") && init?.method === "POST",
        ),
      ).toHaveLength(1),
    );
    // the job panel names the operation and the kind
    expect(
      await screen.findByRole("heading", { name: /Deutsche Strong-Texte importieren/ }),
    ).toBeInTheDocument();
  });

  it("says so when there is no seed file", async () => {
    stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["maintainer"] }),
      "GET /maintainer/seed/status": () => json({ imports: [] }),
      "GET /maintainer/notes/files": () => json([]),
      "GET /maintainer/strongs-german/seed/import/preview": () =>
        json({ ...preview, skipped: true, counts: {} }),
    });
    renderPage();
    expect(
      await within(
        await screen.findByRole("region", { name: "Strong-Beschreibungen (Deutsch)" }),
      ).findByText("Im Seed-Ordner liegt keine Datei mit deutschen Strong-Texten."),
    ).toBeInTheDocument();
  });
});
