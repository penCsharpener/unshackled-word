import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { resetAgentChoice } from "@/lib/strongsGerman/agentChoice";
import { profiles, run, testQueryClient } from "@/test/agentFixtures";
import { StrongsGermanRunCard } from "./StrongsGermanRunCard";

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const germanRun = { ...run, id: 21, mode: "strongs-german", status: "completed", active: false };

function stubFetch() {
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
      .replace(/^\/api/, "")
      .split("?")[0];
    const key = `${init?.method ?? "GET"} ${url}`;
    if (key === "GET /maintainer/agent-runs/profiles") return json(profiles);
    if (key === "GET /maintainer/agent-runs") return json({ runs: [germanRun] });
    if (key === "GET /maintainer/agent-runs/21") return json(germanRun);
    if (key === "POST /maintainer/strongs-german/runs/estimate")
      return json({
        profile: "ollama-cloud",
        model: "gemma4:31b",
        promptVersion: "strongs-german-v1",
        entries: 100,
        texts: 260,
        estimatedInputTokens: 120000,
        estimatedOutputTokens: 80000,
        estimatedCostUsd: 0,
        warnings: [],
      });
    if (key === "GET /maintainer/strongs-german/runs/21/report")
      return json({
        runId: 21,
        proposed: 1,
        rejected: 1,
        proposals: [{ key: "H1254A", kind: "lexicon", text: "erschaffen" }],
        items: [{ key: "G0026", kind: "strongsDef", reason: "line count differs" }],
      });
    if (key === "POST /maintainer/strongs-german/runs") return json({ ...germanRun, id: 22 }, 202);
    if (key === "GET /maintainer/strongs-german/progress") {
      const counts = (kind: string, translatable: number, approved: number, proposed: number) => ({
        kind,
        translatable,
        approved,
        proposed,
        rejected: 1,
        outstanding: translatable - approved - proposed - 1,
      });
      return json({
        kinds: [
          counts("lexicon", 2000, 10, 90),
          counts("derivation", 1500, 0, 75),
          counts("strongsDef", 1500, 0, 75),
        ],
        total: counts("total", 5000, 10, 240),
      });
    }
    return new Response("", { status: 404 });
  });
  vi.stubGlobal("fetch", mock);
  return mock;
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
  resetAgentChoice();
});
afterEach(() => vi.unstubAllGlobals());

describe("StrongsGermanRunCard (roadmap 0036.3)", () => {
  it("estimates, starts with limit and includeRejected, and shows the report of the newest run", async () => {
    const mock = stubFetch();
    render(
      <QueryClientProvider client={testQueryClient()}>
        <MemoryRouter>
          <StrongsGermanRunCard />
        </MemoryRouter>
      </QueryClientProvider>,
    );
    expect(await screen.findByText("260")).toBeInTheDocument();
    expect(await screen.findByText("erschaffen")).toBeInTheDocument();
    expect(screen.getByText("line count differs")).toBeInTheDocument();
    expect(
      await screen.findByText("Per KI übersetzt: 250 von 5.000 Texten, 4.749 offen"),
    ).toBeInTheDocument();
    const progress = screen.getByTestId("strongs-german-progress");
    expect(progress).toHaveTextContent("100 von 2.000");
    expect(screen.getByRole("progressbar", { name: "Übersetzte Texte" })).toHaveAttribute(
      "value",
      "250",
    );

    await userEvent.click(screen.getByRole("switch", { name: "Abgelehnte erneut versuchen" }));
    const start = screen.getByRole("button", { name: "Übersetzungslauf starten" });
    await waitFor(() => expect(start).toBeEnabled());
    await userEvent.click(start);
    await waitFor(() => {
      const bodies = mock.mock.calls
        .filter(
          ([url, init]) => String(url).endsWith("/strongs-german/runs") && init?.method === "POST",
        )
        .map(([, init]) => JSON.parse(String(init?.body)));
      expect(bodies).toEqual([{ limit: 100, profile: "ollama-cloud", includeRejected: true }]);
    });
  });
});
