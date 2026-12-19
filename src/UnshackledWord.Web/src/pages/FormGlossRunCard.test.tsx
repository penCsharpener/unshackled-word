import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { formGlossAgentChoice } from "@/lib/formGlosses/api";
import { profiles, run, testQueryClient } from "@/test/agentFixtures";
import { FormGlossRunCard } from "./FormGlossRunCard";

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const glossRun = { ...run, id: 31, mode: "form-gloss", status: "completed", active: false };

function stubFetch() {
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
      .replace(/^\/api/, "")
      .split("?")[0];
    const key = `${init?.method ?? "GET"} ${url}`;
    if (key === "GET /maintainer/agent-runs/profiles") return json(profiles);
    if (key === "GET /maintainer/agent-runs") return json({ runs: [glossRun] });
    if (key === "GET /maintainer/agent-runs/31") return json(glossRun);
    if (key === "POST /maintainer/grammar-forms/glosses/runs/estimate")
      return json({
        profile: "ollama-cloud",
        model: "gemma4:31b",
        promptVersion: "form-gloss-v1",
        groups: 20,
        codes: 777,
        estimatedInputTokens: 120000,
        estimatedOutputTokens: 80000,
        estimatedCostUsd: 0,
        warnings: [],
      });
    if (key === "GET /maintainer/grammar-forms/glosses/runs/31/report")
      return json({
        runId: 31,
        proposed: 12,
        rejected: 1,
        proposals: [],
        items: [{ lemmaKey: "G3089 λύω", code: "V-AAI-3S", suffix: "", reason: "Empty gloss." }],
      });
    if (key === "POST /maintainer/grammar-forms/glosses/runs")
      return json({ ...glossRun, id: 32 }, 202);
    return new Response("", { status: 404 });
  });
  vi.stubGlobal("fetch", mock);
  return mock;
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
  formGlossAgentChoice.reset();
});
afterEach(() => vi.unstubAllGlobals());

describe("FormGlossRunCard (roadmap 0037.7f)", () => {
  it("estimates, starts with the selection and shows the report of the newest run", async () => {
    const mock = stubFetch();
    render(
      <QueryClientProvider client={testQueryClient()}>
        <FormGlossRunCard />
      </QueryClientProvider>,
    );
    expect(await screen.findByText("777")).toBeInTheDocument();
    expect(await screen.findByText("Empty gloss.")).toBeInTheDocument();
    expect(
      screen.getByText("12 Vorschläge warten auf Prüfung, 1 Antworten abgelehnt"),
    ).toBeInTheDocument();

    await userEvent.click(screen.getByRole("switch", { name: "Abgelehnte erneut versuchen" }));
    const start = screen.getByRole("button", { name: "Lauf starten" });
    await waitFor(() => expect(start).toBeEnabled());
    await userEvent.click(start);
    await waitFor(() => {
      const bodies = mock.mock.calls
        .filter(([url, init]) => String(url).endsWith("/glosses/runs") && init?.method === "POST")
        .map(([, init]) => JSON.parse(String(init?.body)));
      expect(bodies).toEqual([
        {
          language: "grc",
          limit: 20,
          profile: "ollama-cloud",
          partOfSpeech: "verb",
          includeRejected: true,
        },
      ]);
    });
  });
});
