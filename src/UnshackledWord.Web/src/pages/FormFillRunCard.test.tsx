import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { formFillAgentChoice } from "@/lib/formFill/api";
import { profiles, run, testQueryClient } from "@/test/agentFixtures";
import { FormFillRunCard } from "./FormFillRunCard";

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const fillRun = { ...run, id: 41, mode: "form-fill", status: "completed", active: false };

function stubFetch() {
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
      .replace(/^\/api/, "")
      .split("?")[0];
    const key = `${init?.method ?? "GET"} ${url}`;
    if (key === "GET /maintainer/agent-runs/profiles") return json(profiles);
    if (key === "GET /maintainer/agent-runs") return json({ runs: [fillRun] });
    if (key === "GET /maintainer/agent-runs/41") return json(fillRun);
    if (key === "POST /maintainer/grammar-forms/additions/runs/estimate")
      return json({
        profile: "ollama-cloud",
        model: "gemma4:31b",
        promptVersion: "form-fill-v1",
        groups: 10,
        slots: 555,
        estimatedInputTokens: 120000,
        estimatedOutputTokens: 80000,
        estimatedCostUsd: 0,
        warnings: [],
      });
    if (key === "GET /maintainer/grammar-forms/additions/runs/41/report")
      return json({
        runId: 41,
        tableFilter: "finite.indicative.*",
        proposed: 12,
        nulls: 2,
        rejected: 1,
        extras: 0,
        reviewConfirmed: 7,
        reviewEdited: 1,
        reviewRejected: 1,
        proposals: [],
        items: [
          {
            lemmaKey: "G3089 λύω",
            code: "V-PAI-1P",
            kind: "rejected",
            reason: "Already attested.",
          },
        ],
      });
    if (key === "POST /maintainer/grammar-forms/additions/runs")
      return json({ ...fillRun, id: 42 }, 202);
    return new Response("", { status: 404 });
  });
  vi.stubGlobal("fetch", mock);
  return mock;
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
  formFillAgentChoice.reset();
});
afterEach(() => vi.unstubAllGlobals());

describe("FormFillRunCard (roadmap 0037.11f)", () => {
  it("estimates, starts with the table filter and shows the report of the newest run", async () => {
    const mock = stubFetch();
    render(
      <QueryClientProvider client={testQueryClient()}>
        <FormFillRunCard />
      </QueryClientProvider>,
    );
    expect(await screen.findByText("555")).toBeInTheDocument();
    expect(await screen.findByText("Already attested.")).toBeInTheDocument();
    expect(
      screen.getByText("12 Formen vorgeschlagen, 2 ohne solche Form, 1 Antworten abgelehnt"),
    ).toBeInTheDocument();
    expect(screen.getByTestId("form-fill-run-reviewed")).toHaveTextContent(
      "Geprüft: 7 übernommen, 1 bearbeitet, 1 verworfen; 3 offen",
    );

    await userEvent.type(screen.getByRole("textbox", { name: "Tabellen" }), "finite.indicative.*");
    const start = screen.getByRole("button", { name: "Lauf starten" });
    await waitFor(() => expect(start).toBeEnabled());
    await userEvent.click(start);
    await waitFor(() => {
      const bodies = mock.mock.calls
        .filter(([url, init]) => String(url).endsWith("/additions/runs") && init?.method === "POST")
        .map(([, init]) => JSON.parse(String(init?.body)));
      expect(bodies).toEqual([
        {
          language: "grc",
          limit: 20,
          profile: "ollama-cloud",
          partOfSpeech: "verb",
          tableFilter: "finite.indicative.*",
        },
      ]);
    });
  });

  it("re-asks rejected and “no form” cells only with the switch", async () => {
    const mock = stubFetch();
    render(
      <QueryClientProvider client={testQueryClient()}>
        <FormFillRunCard />
      </QueryClientProvider>,
    );
    const reAsk = screen.getByRole("switch", { name: "Abgelehnte und „keine Form“ erneut fragen" });
    expect(reAsk).toHaveAttribute("title", expect.stringContaining("übersprungen"));
    await userEvent.click(reAsk);
    const start = screen.getByRole("button", { name: "Lauf starten" });
    await waitFor(() => expect(start).toBeEnabled());
    await userEvent.click(start);
    await waitFor(() => {
      const bodies = mock.mock.calls
        .filter(([url, init]) => String(url).endsWith("/additions/runs") && init?.method === "POST")
        .map(([, init]) => JSON.parse(String(init?.body)));
      expect(bodies).toEqual([expect.objectContaining({ includeRejected: true })]);
    });
  });

  it("refuses an unusable table filter without a request", async () => {
    stubFetch();
    render(
      <QueryClientProvider client={testQueryClient()}>
        <FormFillRunCard />
      </QueryClientProvider>,
    );
    await userEvent.type(screen.getByRole("textbox", { name: "Tabellen" }), "fin ite");
    expect(screen.getByText(/Tabellen-ID \(finite.indicative.active\)/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Lauf starten" })).toBeDisabled();
  });
});
