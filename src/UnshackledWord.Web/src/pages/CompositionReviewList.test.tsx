import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { CompositionPartView } from "@/lib/composition/review";
import { run, testQueryClient } from "@/test/agentFixtures";
import { proposalsPage } from "@/test/fixtures/composition";
import { CompositionReviewList } from "./CompositionReviewList";

// Every row shows its proposal through `CompositionPartList`; counting its renders per first part tells which row rendered.
const partListRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/CompositionPartList", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/CompositionPartList")>();
  return {
    ...actual,
    CompositionPartList: (props: Parameters<typeof actual.CompositionPartList>[0]) => {
      const first = (props.parts[0] as CompositionPartView | undefined)?.strongs ?? "";
      partListRenders.set(first, (partListRenders.get(first) ?? 0) + 1);
      return actual.CompositionPartList(props);
    },
  };
});

type Handler = (body: unknown, url: string) => Response;
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

/** Stubs fetch by "METHOD /path" prefix (path without /api and query). */
function stubFetch(handlers: Record<string, Handler>) {
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input).replace(/^\/api/, "");
    const key = `${init?.method ?? "GET"} ${url.split("?")[0]}`;
    const body = typeof init?.body === "string" ? JSON.parse(init.body) : undefined;
    return handlers[key]?.(body, url) ?? new Response("", { status: 404 });
  });
  vi.stubGlobal("fetch", mock);
  return mock;
}

const compositionRun = { ...run, id: 12, mode: "composition", status: "completed", active: false };

function defaultHandlers(extra: Record<string, Handler> = {}): Record<string, Handler> {
  return {
    "GET /maintainer/composition/proposals": () => json(proposalsPage),
    "GET /maintainer/agent-runs": () => json({ runs: [compositionRun, run] }),
    ...extra,
  };
}

const proposalCalls = (mock: ReturnType<typeof stubFetch>) =>
  mock.mock.calls
    .map(([url]) => String(url))
    .filter((url) => url.includes("/maintainer/composition/proposals?"));

function renderList() {
  render(
    <QueryClientProvider client={testQueryClient()}>
      <MemoryRouter>
        <CompositionReviewList />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const row = (key: string) =>
  screen
    .getAllByTestId("composition-review-row")
    .find((li) => li.getAttribute("data-key") === key) as HTMLElement;

beforeEach(async () => {
  await i18n.changeLanguage("de");
  partListRenders.clear();
});
afterEach(() => vi.unstubAllGlobals());

describe("CompositionReviewList", () => {
  it("lists the proposals with word, parts, the confirmed set beside them, confidence and run", async () => {
    stubFetch(defaultHandlers());
    renderList();
    expect(await screen.findAllByTestId("composition-review-row")).toHaveLength(3);
    expect(screen.getByText("3 Vorschläge · sortiert nach Sicherheit")).toBeInTheDocument();
    const second = row("G4102");
    expect(within(second).getByText("πίστις")).toBeInTheDocument();
    expect(within(second).getByText(/bisher \(Text\):/)).toBeInTheDocument();
    expect(within(second).getByText("unbekannt")).toBeInTheDocument();
    expect(within(second).getByText("Sicherheit hoch")).toBeInTheDocument();
    expect(within(second).getByText("Lauf #12")).toBeInTheDocument();
    expect(within(row("G4100")).queryByText(/bisher/)).toBeNull();
  });

  it("confirming one row re-renders only that row; it stays visible, dimmed (render count)", async () => {
    const user = userEvent.setup();
    const mock = stubFetch(
      defaultHandlers({
        "POST /maintainer/composition/proposals/confirm": (body) => {
          expect(body).toEqual({ keys: ["G4102"] });
          return json({ done: ["G4102"], skipped: [], entries: [] });
        },
      }),
    );
    renderList();
    await screen.findAllByTestId("composition-review-row");
    const before = new Map(partListRenders);
    await user.click(within(row("G4102")).getByRole("button", { name: "Übernehmen" }));
    expect(await within(row("G4102")).findByText("Übernommen")).toBeInTheDocument();
    expect(row("G4102").className).toContain("opacity-60");
    expect(partListRenders.get("G4102")).toBe(before.get("G4102"));
    expect(partListRenders.get("G2821")).toBe(before.get("G2821"));
    expect(partListRenders.get("G3982")).toBeGreaterThan(before.get("G3982") ?? 0);
    expect(screen.getAllByTestId("composition-review-row")).toHaveLength(3);
    expect(proposalCalls(mock)).toHaveLength(1);
  });

  it("rejects a row and shows a refused confirm's message in the row", async () => {
    const user = userEvent.setup();
    stubFetch(
      defaultHandlers({
        "POST /maintainer/composition/proposals/reject": (body) => {
          expect(body).toEqual({ keys: ["G2564"] });
          return json({ done: ["G2564"], skipped: [], entries: [] });
        },
        "POST /maintainer/composition/proposals/confirm": () =>
          json(
            {
              statusCode: 409,
              errors: { generalErrors: ["G4100 has a human set; send replaceHuman."] },
            },
            409,
          ),
      }),
    );
    renderList();
    await screen.findAllByTestId("composition-review-row");
    await user.click(within(row("G2564")).getByRole("button", { name: "Verwerfen" }));
    expect(await within(row("G2564")).findByText("Verworfen")).toBeInTheDocument();

    await user.click(within(row("G4100")).getByRole("button", { name: "Übernehmen" }));
    expect(await within(row("G4100")).findByRole("alert")).toHaveTextContent(
      "G4100 has a human set",
    );
    expect(within(row("G4100")).getByRole("button", { name: "Übernehmen" })).toBeEnabled();
  });

  it("filters by language and state", async () => {
    const user = userEvent.setup();
    const mock = stubFetch(defaultHandlers());
    renderList();
    await screen.findAllByTestId("composition-review-row");
    await user.selectOptions(screen.getByLabelText("Sprache:"), "hebrew");
    await waitFor(() =>
      expect(proposalCalls(mock).some((u) => u.includes("lang=hebrew"))).toBe(true),
    );
    await user.selectOptions(screen.getByLabelText("Zustand:"), "new");
    await waitFor(() => expect(screen.getAllByTestId("composition-review-row")).toHaveLength(2));
    await user.selectOptions(screen.getByLabelText("Zustand:"), "replaces");
    expect(screen.getAllByTestId("composition-review-row")).toHaveLength(1);
  });

  it("bulk confirm needs a chosen run and asks in a dialog first", async () => {
    const user = userEvent.setup();
    const mock = stubFetch(
      defaultHandlers({
        "POST /maintainer/composition/proposals/confirm": (body) => {
          expect(body).toEqual({ runId: 12, confidence: "high" });
          return json({
            done: ["G4100", "G2564"],
            skipped: [{ key: "G4102", reason: "human set" }],
            entries: [],
          });
        },
      }),
    );
    renderList();
    await screen.findAllByTestId("composition-review-row");
    const bulk = screen.getByRole("button", { name: /Alle sicheren übernehmen/ });
    expect(bulk).toBeDisabled();
    expect(screen.getByText("Für die Sammelbestätigung einen Lauf wählen.")).toBeInTheDocument();

    const runSelect = screen.getByLabelText("Lauf:");
    await waitFor(() => expect(within(runSelect).getAllByRole("option")).toHaveLength(2));
    await user.selectOptions(runSelect, "12");
    await waitFor(() => expect(proposalCalls(mock).some((u) => u.includes("runId=12"))).toBe(true));
    await user.click(screen.getByRole("button", { name: "Alle sicheren übernehmen (3)" }));
    const dialog = await screen.findByRole("dialog", { name: "Sichere Vorschläge übernehmen?" });
    expect(dialog).toHaveTextContent("Lauf #12");
    const callsBefore = proposalCalls(mock).length;
    await user.click(within(dialog).getByRole("button", { name: "Übernehmen" }));
    expect(await screen.findByText("2 übernommen, 1 übersprungen.")).toBeInTheDocument();
    await waitFor(() => expect(proposalCalls(mock).length).toBeGreaterThan(callsBefore));
  });
});
