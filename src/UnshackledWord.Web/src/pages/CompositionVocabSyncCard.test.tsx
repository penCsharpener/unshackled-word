import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { json, stubApi } from "@/test/authHelpers";
import { CompositionVocabSyncCard } from "./CompositionVocabSyncCard";

beforeEach(() => {
  i18n.changeLanguage("en");
});
afterEach(() => vi.unstubAllGlobals());

const step = (action: string) => ({
  kind: "composition",
  action,
  counts: {
    candidates: 3334,
    inserted: 1031,
    replaced: 2,
    proposed: 5,
    unchanged: 7,
    skipped: 265,
    disagreements: 1,
  },
  lists: {
    disagreements: {
      total: 1,
      items: ["G1607 ἐκπορεύομαι: text parse ἐκ + G9998 | vocab ἐκ + πορεύομαι (proposal)"],
    },
    skippedRows: { total: 1, items: ["G0094 ἄδικος: root of the AI is the word itself"] },
  },
  reportFiles: [],
});

const job = (action: string) => ({
  id: "j1",
  operation: "compositionVocabSync",
  kind: "composition",
  status: "succeeded",
  startedAt: "2026-12-06T10:00:00Z",
  finishedAt: "2026-12-06T10:00:05Z",
  log: [],
  result: { steps: [step(action)] },
});

function renderCard() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <ul>
        <CompositionVocabSyncCard />
      </ul>
    </QueryClientProvider>,
  );
}

function posts(fetchMock: ReturnType<typeof stubApi>) {
  return fetchMock.mock.calls
    .filter(([url, init]) => url.endsWith("/vocab-sync") && init?.method === "POST")
    .map(([, init]) => JSON.parse(String(init?.body)) as Record<string, unknown>);
}

describe("CompositionVocabSyncCard", () => {
  it("shows that nothing ran yet and starts a preview and then the real sync", async () => {
    let current: { job?: ReturnType<typeof job> } = {};
    const fetchMock = stubApi({
      "GET /maintainer/composition/vocab-sync": () => json(current),
      "POST /maintainer/composition/vocab-sync": () => {
        current = { job: job("vocabSyncPreview") };
        return json(current.job, 202);
      },
    });
    renderCard();

    expect(await screen.findByText("Not run yet")).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Preview" }));
    await waitFor(() => expect(posts(fetchMock)).toEqual([{ dryRun: true }]));

    expect(
      await screen.findByText(/Preview .* 1,033 would be written, 5 proposals, 265 skipped/),
    ).toBeInTheDocument();
    expect(screen.getByText("Differs from the text parse")).toBeInTheDocument();
    expect(screen.getByText("Vocab keys with a root")).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Take over from vocab roots" }));
    await waitFor(() => expect(posts(fetchMock)).toEqual([{ dryRun: true }, { dryRun: false }]));
  });

  it("says that another job is running on a 409", async () => {
    stubApi({
      "GET /maintainer/composition/vocab-sync": () => json({}),
      "POST /maintainer/composition/vocab-sync": () => new Response("", { status: 409 }),
    });
    renderCard();

    await userEvent.click(
      await screen.findByRole("button", { name: "Take over from vocab roots" }),
    );

    expect(
      await screen.findByText("Another seed or vocabulary job is already running."),
    ).toBeInTheDocument();
  });

  it("shows the state of a running job and disables both buttons", async () => {
    stubApi({
      "GET /maintainer/composition/vocab-sync": () =>
        json({
          job: { ...job("vocabSync"), status: "running", finishedAt: undefined, result: undefined },
        }),
    });
    renderCard();

    expect(await screen.findByText("running")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Preview" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Take over from vocab roots" })).toBeDisabled();
  });
});
