import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { SeedJob, SeedStatus } from "@/lib/maintainer/seedJobs";
import { json, stubApi } from "@/test/authHelpers";
import { SeedRoundTripSection } from "./SeedRoundTripSection";

beforeEach(() => i18n.changeLanguage("de"));
afterEach(() => vi.unstubAllGlobals());

function renderSection() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <SeedRoundTripSection />
    </QueryClientProvider>,
  );
}

const exported: SeedJob = {
  id: "p1",
  operation: "printLayoutsExport",
  kind: "printLayouts",
  status: "succeeded",
  startedAt: "2026-12-25T10:00:00Z",
  log: [],
  result: {
    steps: [
      {
        kind: "printLayouts",
        action: "export",
        counts: { editions: 2, pages: 37, breaks: 5 },
        lists: {},
        reportFiles: [],
      },
    ],
  },
};

const button = () => screen.findByRole("button", { name: "Druckausgaben exportieren" });

describe("SeedRoundTripSection export of the printed editions (0040.14f)", () => {
  it("starts the export job and shows its counts", async () => {
    let current: SeedStatus = { imports: [] };
    const fetchMock = stubApi({
      "GET /maintainer/seed/status": () => json(current),
      "POST /maintainer/print-layouts/export": () => {
        current = { imports: [], job: exported };
        return json(exported, 202);
      },
    });
    renderSection();
    await userEvent.click(await button());

    expect(await screen.findByRole("status")).toHaveTextContent("fertig");
    expect(
      screen.getByRole("heading", { name: /Druckausgaben exportieren · Druckausgaben/ }),
    ).toBeInTheDocument();
    expect(screen.getByText("37")).toBeInTheDocument();
    expect(screen.getByText("Absätze")).toBeInTheDocument();
    expect(fetchMock.mock.calls.filter(([, init]) => init?.method === "POST")).toHaveLength(1);
  });

  it.each([
    [409, "maintainer.seedJobs.busy"],
    [422, "imports.printLayouts.noAssets"],
  ])("explains a %i", async (status, key) => {
    stubApi({
      "GET /maintainer/seed/status": () => json({ imports: [] }),
      "POST /maintainer/print-layouts/export": () => json({}, status),
    });
    renderSection();
    await userEvent.click(await button());
    expect(await screen.findByText(i18n.t(key))).toBeInTheDocument();
  });
});
