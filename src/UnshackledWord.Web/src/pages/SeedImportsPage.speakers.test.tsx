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
import { SeedJobResultView } from "./SeedJobResultView";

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

const counts = {
  inserted: 7,
  updated: 1,
  unchanged: 30,
  kept: 2,
  skipped: 5,
  proposalsInserted: 4,
  proposalsKept: 3,
  itemsInserted: 9,
  itemsUpdated: 0,
  itemsUnchanged: 8,
  itemsKept: 6,
  speakersInserted: 1,
};
const preview = { kind: "speaker-tags", action: "preview", counts, lists: {}, reportFiles: [] };
const importJob: SeedJob = {
  id: "s1",
  operation: "speakerTagsSeedImport",
  kind: "speaker-tags",
  status: "running",
  startedAt: "2026-12-26T10:00:00Z",
  log: [],
};
const card = () => screen.findByRole("region", { name: "Wer spricht" });

function stub(report: unknown) {
  let current: { imports: never[]; job?: SeedJob } = { imports: [] };
  return stubApi({
    "GET /auth/me": () => json({ ...me, roles: ["maintainer"] }),
    "GET /maintainer/seed/status": () => json(current),
    "GET /maintainer/notes/files": () => json([]),
    "GET /maintainer/speakers/seed/import/preview": () => json(report),
    "POST /maintainer/speakers/seed/import": () => {
      current = { imports: [], job: importJob };
      return json(importJob, 202);
    },
  });
}

describe("SeedImportsPage card Wer spricht (0041.9f)", () => {
  it("shows the preview counts and imports with one click", async () => {
    const fetchMock = stub(preview);
    renderPage();
    expect(
      await within(await card()).findByText(
        "Vorschau: Wörter 7 neu, 1 geändert, 30 unverändert, 2 lokal behalten, 5 übersprungen; offene Vorschläge 4 neu, 3 nicht übernommen; KI-Antworten 9 neu, 0 geändert, 8 unverändert, 6 lokal behalten; neue Sprecher 1.",
      ),
    ).toBeInTheDocument();
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === "POST")).toBe(false);

    await userEvent.click(
      within(await card()).getByRole("button", { name: "Sprecher-Markierungen importieren" }),
    );
    await waitFor(() =>
      expect(
        fetchMock.mock.calls.filter(
          ([url, init]) => String(url).endsWith("/speakers/seed/import") && init?.method === "POST",
        ),
      ).toHaveLength(1),
    );
    expect(
      await screen.findByRole("heading", { name: /Sprecher-Markierungen importieren/ }),
    ).toBeInTheDocument();
  });

  it("says so when the files are empty or missing", async () => {
    stub({ ...preview, counts: {} });
    renderPage();
    expect(
      await within(await card()).findByText(
        "Im Seed-Ordner liegen noch keine Sprecher-Markierungen.",
      ),
    ).toBeInTheDocument();
  });

  it("says that the speaker list is missing", async () => {
    stub({ ...preview, skipped: true, reason: "speakers-missing", counts: {} });
    renderPage();
    expect(
      await within(await card()).findByText(/erst die Einrichtungsschritte/),
    ).toBeInTheDocument();
  });

  it("names every count of the result in both languages", async () => {
    const job: SeedJob = {
      ...importJob,
      status: "succeeded",
      result: {
        steps: [{ kind: "speaker-tags", action: "import", counts, lists: {}, reportFiles: [] }],
      },
    };
    for (const [language, label] of [
      ["de", "KI-Antworten neu"],
      ["en", "New AI answers"],
    ]) {
      await i18n.changeLanguage(language);
      const view = render(<SeedJobResultView job={job} />);
      expect(screen.getByText(label as string)).toBeInTheDocument();
      expect(view.container.textContent).not.toContain("maintainer.seed");
      view.unmount();
    }
  });
});
