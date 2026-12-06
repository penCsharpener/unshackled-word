import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { json, me, stubApi } from "@/test/authHelpers";
import { fixtureStructure } from "@/test/fixtures/bibleStructure";
import { DataQualityPage } from "./DataQualityPage";

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter([{ path: "/edit/quality", element: <DataQualityPage /> }], {
    initialEntries: ["/edit/quality"],
  });
  return render(
    <QueryClientProvider client={client}>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
}

const unmapped = (side: string) => ({ side, total: 0, byClass: [], byBook: [], top: [] });
const overview = {
  refreshedAt: "2026-12-06T14:05:00Z",
  refreshing: false,
  totals: { germanWords: 722418, sourceWords: 448312 },
  checks: [
    { code: "U1", tier: 1, count: 0, errorCount: 0 },
    { code: "W1", tier: 1, count: 2, errorCount: 2 },
    { code: "W2", tier: 1, count: 0, errorCount: 0 },
    { code: "W3", tier: 1, count: 1, errorCount: 1 },
    { code: "W4", tier: 1, count: 0, errorCount: 0 },
  ],
};

describe("DataQualityPage group Wortbildung (0034.14f)", () => {
  beforeEach(async () => {
    await i18n.changeLanguage("de");
  });
  afterEach(() => vi.unstubAllGlobals());

  it("shows the W checks as their own group with titles and help, not under Zuordnung", async () => {
    stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["maintainer"] }),
      "GET /meta-bible/structure": () => json(fixtureStructure),
      "GET /dataQuality/overview": () => json(overview),
      "GET /dataQuality/unmapped/german?content=true&top=10": () => json(unmapped("german")),
      "GET /dataQuality/unmapped/greek?content=true&top=10": () => json(unmapped("greek")),
      "GET /dataQuality/unmapped/hebrew?content=true&top=10": () => json(unmapped("hebrew")),
      "GET /dataQuality/coverage?metric=german": () => json({ metric: "german", books: [] }),
    });
    renderPage();

    expect(await screen.findByRole("heading", { name: "Wortbildung" })).toBeInTheDocument();
    expect(
      screen.getByRole("button", {
        name: /W1 Prüfzeile und Bestandteile widersprechen sich.*Fehler/,
      }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: /W2 Bestandteil in falscher Sprache.*Unauffällig/ }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: /W3 Bestätigter Kreis.*Fehler/ }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: /W4 Schlüssel fehlt im Lexikon/ }),
    ).toBeInTheDocument();
    // help text of the group and of a check (collapsed details are still in the DOM)
    expect(screen.getByText(/^Wortbildung – prüft die Angaben/)).toBeInTheDocument();
    expect(
      screen.getByText(/Nur „entlehnt aus“ darf zwischen Griechisch und Hebräisch wechseln/),
    ).toBeInTheDocument();
  });
});
