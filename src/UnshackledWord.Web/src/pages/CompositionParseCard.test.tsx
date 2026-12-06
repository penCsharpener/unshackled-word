import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { json, stubApi } from "@/test/authHelpers";
import { CompositionParseCard } from "./CompositionParseCard";

beforeEach(() => {
  i18n.changeLanguage("de");
});
afterEach(() => vi.unstubAllGlobals());

const step = (action: string, counts: Record<string, number>) => ({
  kind: "composition",
  action,
  counts,
  lists: {
    added: { total: 42, items: ["G0094", "G0095"] },
    changed: { total: 1, items: ["H1870"] },
    disagreements: { total: 1, items: ["G1607: ἐκ + πορεύομαι | ἐκπορεύομαι"] },
  },
  reportFiles: [],
});

const job = (action: string, counts: Record<string, number>, status = "succeeded") => ({
  id: "p1",
  operation: "compositionParse",
  kind: "composition",
  status,
  startedAt: "2026-12-06T10:00:00Z",
  finishedAt: status === "running" ? undefined : "2026-12-06T10:00:05Z",
  log: [],
  error: status === "failed" ? "dictionary is empty" : undefined,
  result: status === "succeeded" ? { steps: [step(action, counts)] } : undefined,
});

const diffCounts = { added: 42, changed: 17, removed: 3, unchanged: 13210, protected: 1401 };

function renderCard() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  const view = render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <ul>
          <CompositionParseCard />
        </ul>
      </MemoryRouter>
    </QueryClientProvider>,
  );
  return { ...view, client };
}

function posts(fetchMock: ReturnType<typeof stubApi>) {
  return fetchMock.mock.calls
    .filter(([url, init]) => url.endsWith("/composition/parse") && init?.method === "POST")
    .map(([, init]) => JSON.parse(String(init?.body)) as Record<string, unknown>);
}

describe("CompositionParseCard", () => {
  it("previews first, shows the diff panel and only then lets the maintainer apply", async () => {
    let current: { job?: ReturnType<typeof job> } = {};
    let posted = 0;
    const fetchMock = stubApi({
      "GET /maintainer/composition/parse": () => json(current),
      "POST /maintainer/composition/parse": () => {
        posted += 1;
        current = { job: job(posted === 1 ? "parsePreview" : "parse", diffCounts) };
        return json(current.job, 202);
      },
    });
    const { client } = renderCard();
    const invalidate = vi.spyOn(client, "invalidateQueries");

    expect(await screen.findByText("Noch nicht gelaufen")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Übernehmen" })).toBeDisabled();

    await userEvent.click(screen.getByRole("button", { name: "Vorschau" }));
    await waitFor(() => expect(posts(fetchMock)).toEqual([{ dryRun: true }]));

    expect(
      await screen.findByText(/Vorschau .* 42 neu, 17 geändert, 3 entfallen/),
    ).toBeInTheDocument();
    expect(screen.getByText(/Vorschau, nichts geschrieben/)).toBeInTheDocument();
    for (const [title, value] of [
      ["neu", "42"],
      ["geändert", "17"],
      ["entfallen", "3"],
      ["unverändert", "13.210"],
      ["behalten (Vokabeln, KI, manuell)", "1.401"],
    ] as const) {
      expect(screen.getByText(title, { selector: "span.min-w-0" })).toBeInTheDocument();
      expect(screen.getByText(value)).toBeInTheDocument();
    }
    // lists: the key links to the Strong's page, the total says how many more there are
    expect(screen.getByText("Neu (42)")).toBeInTheDocument();
    expect(screen.getByText("… und 40 weitere (siehe Berichtsdatei)")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "G0094" })).toHaveAttribute(
      "href",
      "/bible/strongs/G0094",
    );
    expect(
      within(
        screen
          .getByText("Abweichung zwischen Wörterbuch und Abbott-Smith (1)")
          .closest("details") as HTMLElement,
      ).getByRole("link", { name: "G1607" }),
    ).toBeInTheDocument();
    expect(invalidate).not.toHaveBeenCalledWith({
      queryKey: ["maintainer", "composition", "status"],
    });

    await userEvent.click(screen.getByRole("button", { name: "Übernehmen" }));
    await waitFor(() => expect(posts(fetchMock)).toEqual([{ dryRun: true }, { dryRun: false }]));
    expect(await screen.findByText(/Geschrieben\./)).toBeInTheDocument();
    // the written parse refreshes the coverage tiles
    await waitFor(() =>
      expect(invalidate).toHaveBeenCalledWith({
        queryKey: ["maintainer", "composition", "status"],
      }),
    );
    // after the write there is no preview any more: apply is off again
    expect(screen.getByRole("button", { name: "Übernehmen" })).toBeDisabled();
  });

  it("keeps apply off when the preview has nothing to write", async () => {
    stubApi({
      "GET /maintainer/composition/parse": () =>
        json({ job: job("parsePreview", { ...diffCounts, added: 0, changed: 0, removed: 0 }) }),
    });
    renderCard();
    expect(await screen.findByText(/Vorschau, nichts geschrieben/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Übernehmen" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Vorschau" })).toBeEnabled();
  });

  it("shows the running state and disables both buttons", async () => {
    stubApi({
      "GET /maintainer/composition/parse": () => json({ job: job("parse", {}, "running") }),
    });
    renderCard();
    expect(await screen.findByText("läuft")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Vorschau" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Übernehmen" })).toBeDisabled();
  });

  it("shows the message of a failed job and the busy conflict of a start", async () => {
    stubApi({
      "GET /maintainer/composition/parse": () => json({ job: job("parse", {}, "failed") }),
      "POST /maintainer/composition/parse": () => new Response("", { status: 409 }),
    });
    renderCard();
    expect(
      await screen.findByText("Der Lauf ist fehlgeschlagen. dictionary is empty"),
    ).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Vorschau" }));
    expect(
      await screen.findByText(/Es läuft bereits ein Seed- oder Vokabel-Auftrag\./),
    ).toBeInTheDocument();
  });
});
