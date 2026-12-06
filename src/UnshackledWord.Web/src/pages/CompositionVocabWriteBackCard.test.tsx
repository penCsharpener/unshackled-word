import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { json, stubApi } from "@/test/authHelpers";
import { CompositionVocabWriteBackCard } from "./CompositionVocabWriteBackCard";

beforeEach(() => {
  i18n.changeLanguage("en");
});
afterEach(() => vi.unstubAllGlobals());

const row = (key: string, action: string, extra: Record<string, unknown> = {}) =>
  JSON.stringify({
    key,
    entryId: 19,
    word: "ἐκπορεύομαι",
    action,
    source: "human",
    before: "ἐκ + πορεύομαι G4198",
    after: "ἐκ + ἔρχομαι G2064",
    ...extra,
  });

const step = (action: string) => ({
  kind: "composition",
  action,
  counts: {
    candidates: 40,
    inserted: 2,
    replaced: 1,
    unchanged: 30,
    conflicts: 1,
    skipped: 6,
  },
  lists: {
    inserted: {
      total: 2,
      items: [row("G1607", "insert", { before: null }), row("G1608", "insert")],
    },
    replaced: { total: 1, items: [row("G1609", "replace")] },
    conflicts: {
      total: 1,
      items: [row("G1610", "conflict", { reason: "the vocab root is manual", source: "ai" })],
    },
    skippedRows: {
      total: 1,
      items: [
        row("G1611", "skip", {
          reason: "a prefix is not one of the prepositions of the vocab roots",
        }),
      ],
    },
  },
  reportFiles: [],
});

const job = (action: string) => ({
  id: "j1",
  operation: "compositionVocabWriteBack",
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
      <MemoryRouter>
        <ul>
          <CompositionVocabWriteBackCard />
        </ul>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

function posts(fetchMock: ReturnType<typeof stubApi>) {
  return fetchMock.mock.calls
    .filter(([url, init]) => url.endsWith("/to-vocab") && init?.method === "POST")
    .map(([, init]) => JSON.parse(String(init?.body)) as Record<string, unknown>);
}

describe("CompositionVocabWriteBackCard", () => {
  it("previews first, lists the keys with links and applies only after a preview", async () => {
    let current: { job?: ReturnType<typeof job> } = {};
    let calls = 0;
    const fetchMock = stubApi({
      "GET /maintainer/composition/to-vocab": () => json(current),
      "POST /maintainer/composition/to-vocab": () => {
        // the first call is the preview, the second the apply
        current = { job: job(calls++ === 0 ? "vocabWriteBackPreview" : "vocabWriteBack") };
        return json(current.job, 202);
      },
    });
    renderCard();

    expect(await screen.findByText("Not run yet")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Apply" })).toBeDisabled();

    await userEvent.click(screen.getByRole("button", { name: "Preview" }));
    await waitFor(() => expect(posts(fetchMock)).toEqual([{ dryRun: true }]));

    expect(
      await screen.findByText(/Preview .* 3 would be written, 1 conflicts, 6 skipped/),
    ).toBeInTheDocument();

    const conflicts = screen.getByRole("table", { name: /Conflicts/ });
    expect(within(conflicts).getByRole("link", { name: "G1610" })).toHaveAttribute(
      "href",
      "/bible/strongs/G1610",
    );
    expect(within(conflicts).getByRole("link", { name: "ἐκπορεύομαι" })).toHaveAttribute(
      "href",
      "/edit/vocab/19",
    );
    expect(
      within(conflicts).getByText("The vocab root is manual and stays untouched."),
    ).toBeInTheDocument();
    expect(within(conflicts).getByText("conflict")).toBeInTheDocument();
    expect(
      within(screen.getByRole("table", { name: "Inserted" })).getAllByRole("row"),
    ).toHaveLength(3);

    await userEvent.click(screen.getByRole("button", { name: "Apply" }));
    await waitFor(() => expect(posts(fetchMock)).toEqual([{ dryRun: true }, { dryRun: false }]));

    expect(
      await screen.findByText(/Last .* 3 written, 1 conflicts, 6 skipped/),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Apply" })).toBeDisabled();
  });

  it("says that another job is running on a 409", async () => {
    stubApi({
      "GET /maintainer/composition/to-vocab": () => json({}),
      "POST /maintainer/composition/to-vocab": () => new Response("", { status: 409 }),
    });
    renderCard();

    await userEvent.click(await screen.findByRole("button", { name: "Preview" }));

    expect(
      await screen.findByText("Another seed or vocabulary job is already running."),
    ).toBeInTheDocument();
  });

  it("shows the state of a running job and disables both buttons", async () => {
    stubApi({
      "GET /maintainer/composition/to-vocab": () =>
        json({
          job: {
            ...job("vocabWriteBackPreview"),
            status: "running",
            finishedAt: undefined,
            result: undefined,
          },
        }),
    });
    renderCard();

    expect(await screen.findByText("running")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Preview" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Apply" })).toBeDisabled();
  });
});
