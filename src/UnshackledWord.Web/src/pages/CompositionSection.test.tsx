import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { json, stubApi } from "@/test/authHelpers";
import { CompositionSection } from "./CompositionSection";

beforeEach(() => {
  i18n.changeLanguage("en");
});
afterEach(() => vi.unstubAllGlobals());

const profile = {
  name: "ollama",
  kind: "ollama",
  model: "qwen3",
  usable: true,
  maxParallel: 1,
  models: [
    {
      tag: "qwen3",
      inputPricePerMillion: 0,
      cachedInputPricePerMillion: 0,
      outputPricePerMillion: 0,
    },
  ],
};

const estimate = {
  language: "greek",
  profile: "ollama",
  model: "qwen3",
  promptVersion: "composition-greek-v1",
  entries: 50,
  batches: 2,
  batchSize: 25,
  fromRank: 1,
  toRank: 200,
  estimatedInputTokens: 61000,
  estimatedOutputTokens: 3000,
  estimatedCostUsd: 0.2,
  warnings: [],
};

const run = {
  id: 11,
  profile: "ollama",
  model: "qwen3",
  promptVersion: "composition-greek-v1",
  book: 2,
  fromRefId: 1,
  toRefId: 200,
  mode: "composition",
  status: "completed",
  statusNote: "Proposed 47 sets (30 with parts, 12 primitive, 2 foreign, 3 unknown)",
  inputTokens: 61000,
  cachedInputTokens: 0,
  outputTokens: 3000,
  costUsd: 0.19,
  cacheRate: 0,
  createdAt: "2026-12-06T09:00:00Z",
  packages: 2,
  packagesCompleted: 2,
  packagesFailed: 0,
  proposedVerses: 0,
  flaggedVerses: 0,
  openProposals: 0,
  active: false,
};

const report = {
  runId: 11,
  rejected: 1,
  flagged: 1,
  items: [
    {
      key: "G0094",
      lemma: "ἄδικος",
      kind: "rejected",
      reason: "Key G9999 is not in the lexicon.",
      answer: "links: stem G9999",
    },
    {
      key: "H1254A",
      lemma: "בָּרָא",
      kind: "flagged",
      reason: "Low confidence.",
    },
  ],
};

function renderSection() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <CompositionSection />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

function posts(fetchMock: ReturnType<typeof stubApi>, path: string) {
  return fetchMock.mock.calls
    .filter(([url, init]) => url.endsWith(path) && init?.method === "POST")
    .map(([, init]) => JSON.parse(String(init?.body)) as Record<string, unknown>);
}

describe("CompositionSection run card", () => {
  it("estimates first, starts with the same body and lists rejected and flagged entries with Strong's links", async () => {
    const fetchMock = stubApi({
      "GET /maintainer/agent-runs/profiles": () => json([profile]),
      "GET /maintainer/agent-runs?limit=50": () => json({ runs: [] }),
      "POST /maintainer/composition/runs/estimate": () => json(estimate),
      "POST /maintainer/composition/runs": () => json(run, 202),
      "GET /maintainer/agent-runs/11": () => json(run),
      "GET /maintainer/composition/runs/11/report": () => json(report),
    });
    renderSection();

    const start = await screen.findByRole("button", { name: "Start word formation run" });
    expect(start).toBeDisabled();
    expect(await screen.findByText("Ranks 1 to 200")).toBeInTheDocument();
    await waitFor(() => expect(start).toBeEnabled());

    await userEvent.click(start);

    const body = { language: "greek", fromRank: 1, toRank: 200, batchSize: 25, profile: "ollama" };
    await waitFor(() => expect(posts(fetchMock, "/maintainer/composition/runs")).toEqual([body]));
    expect(posts(fetchMock, "/maintainer/composition/runs/estimate").at(-1)).toEqual(body);

    expect(await screen.findByText(/Proposed 47 sets/)).toBeInTheDocument();
    expect(await screen.findByText("Report: 1 rejected, 1 flagged")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "ἄδικος G0094" })).toHaveAttribute(
      "href",
      "/bible/strongs/G0094",
    );
    expect(screen.getByRole("link", { name: "בָּרָא H1254A" })).toHaveAttribute(
      "href",
      "/bible/strongs/H1254A",
    );
    expect(screen.getByText("Key G9999 is not in the lexicon.")).toBeInTheDocument();
    expect(screen.getByText("links: stem G9999")).toBeInTheDocument();
  });

  it("sends the language and the option to check checked entries again", async () => {
    const fetchMock = stubApi({
      "GET /maintainer/agent-runs/profiles": () => json([profile]),
      "GET /maintainer/agent-runs?limit=50": () => json({ runs: [] }),
      "POST /maintainer/composition/runs/estimate": () => json(estimate),
    });
    renderSection();

    const card = await waitFor(() => {
      const element = document.querySelector<HTMLElement>('[data-run-kind="composition"]');
      if (!element) throw new Error("composition run card missing");
      return element;
    });
    await userEvent.selectOptions(await within(card).findByLabelText("Language:"), "hebrew");
    await userEvent.click(
      within(card).getByRole("switch", { name: "Check checked entries again" }),
    );

    await waitFor(() =>
      expect(posts(fetchMock, "/maintainer/composition/runs/estimate").at(-1)).toEqual({
        language: "hebrew",
        fromRank: 1,
        toRank: 200,
        batchSize: 25,
        profile: "ollama",
        includeChecked: true,
      }),
    );
  });

  it("says so when no entry of the range is unchecked", async () => {
    stubApi({
      "GET /maintainer/agent-runs/profiles": () => json([profile]),
      "GET /maintainer/agent-runs?limit=50": () => json({ runs: [] }),
      "POST /maintainer/composition/runs/estimate": () =>
        json({ errors: { generalErrors: ["No entry"] } }, 404),
    });
    renderSection();

    expect(await screen.findByText("No entry in this range is unchecked.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Start word formation run" })).toBeDisabled();
  });
});
