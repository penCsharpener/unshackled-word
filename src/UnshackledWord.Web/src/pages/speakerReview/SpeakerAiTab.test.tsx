import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ComponentProps } from "react";
import { createMemoryRouter, type Link, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import {
  type SpeakerRunEstimate,
  type SpeakerRunReport,
  speakerAiAgentChoice,
} from "@/lib/speakerAi/api";
import { fixtureBooks } from "@/test/fixtures/bibleStructure";
import { SpeakerReviewPage } from "../SpeakerReviewPage";

/** Renders of the link of every report row, by target. */
const renders = vi.hoisted(() => new Map<string, number>());
vi.mock("react-router", async (original) => {
  const actual = await original<Record<string, unknown>>();
  const Real = actual.Link as typeof Link;
  return {
    ...actual,
    Link: (props: ComponentProps<typeof Link>) => {
      const to = String(props.to);
      if (to.includes("speakers=")) renders.set(to, (renders.get(to) ?? 0) + 1);
      return <Real {...props} />;
    },
  };
});

const profile = {
  name: "test",
  kind: "openai",
  model: "model-a",
  usable: true,
  keyRequired: false,
  keyStatus: "not_required",
  maxParallel: 1,
  models: [
    {
      tag: "model-a",
      inputPricePerMillion: 1,
      cachedInputPricePerMillion: 1,
      outputPricePerMillion: 1,
    },
    {
      tag: "model-b",
      inputPricePerMillion: 0,
      cachedInputPricePerMillion: 0,
      outputPricePerMillion: 0,
    },
  ],
};

const estimate: SpeakerRunEstimate = {
  profile: "test",
  model: "model-a",
  promptVersion: "speaker-tag-v1",
  passages: 17,
  verses: 20,
  words: 210,
  requests: 4,
  estimatedInputTokens: 30000,
  estimatedCachedInputTokens: 8000,
  estimatedOutputTokens: 3000,
  estimatedCostUsd: 0.25,
  maxTokens: 1500000,
  maxCostUsd: 2,
  exceedsCap: false,
  calibrationNeeded: false,
  warnings: [],
};

const calibration = {
  runId: 3,
  model: "model-a",
  promptVersion: "speaker-tag-v1",
  finishedAt: "2026-12-26T10:00:00Z",
  verses: 100,
  words: 1268,
  matching: 1200,
  wrong: 40,
  unknown: 20,
  border: 8,
  speeches: 173,
  speechesRight: 165,
  agreement: 0.9496,
  unknownShare: 0.016,
  passed: false,
};

const run = (over: Record<string, unknown> = {}) => ({
  id: 7,
  profile: "test",
  model: "model-a",
  promptVersion: "speaker-tag-v1",
  book: 40,
  fromRefId: 40001001,
  toRefId: 40999999,
  mode: "speaker-tag",
  scope: "speakers:1",
  status: "completed",
  inputTokens: 100,
  cachedInputTokens: 0,
  outputTokens: 20,
  costUsd: 0.01,
  estimatedCostUsd: 0.02,
  cacheRate: 0,
  createdAt: "2026-12-26T09:00:00Z",
  packages: 4,
  packagesCompleted: 4,
  packagesFailed: 0,
  proposedVerses: 0,
  flaggedVerses: 0,
  openProposals: 0,
  active: false,
  ...over,
});

const report = (over: Partial<SpeakerRunReport> = {}): SpeakerRunReport => ({
  runId: 7,
  selection: "gaps",
  bibleBookId: 1,
  passages: 17,
  answered: 8,
  failed: 1,
  words: 90,
  proposed: 12,
  unknown: 2,
  invalid: 1,
  same: 3,
  overtaken: 0,
  review: { pending: 12, accepted: 0, changed: 0, rejected: 0, superseded: 0 },
  items: [
    {
      kind: "unknown",
      id: 1,
      bibleBookId: 1,
      chapter: 3,
      verse: 2,
      name: "Schlange",
      suggestedSpeakerId: 5,
      reason: "nicht in der Liste",
    },
    { kind: "failed", bibleBookId: 1, chapter: 4, verse: 1, toVerse: 3, reason: "HTTP 500" },
  ],
  speakers: [{ id: 5, key: "peter", nameDe: "Petrus", nameEn: "Peter" }],
  ...over,
});

interface Sent {
  url: string;
  method: string;
  body?: Record<string, unknown>;
}

let calls: Sent[] = [];
let runs: ReturnType<typeof run>[] = [];
let reportData = report();
let estimateOf: (body: Record<string, unknown>) => SpeakerRunEstimate | number;
let startAnswer: { status: number; body: unknown };
let usable = true;

function stubFetch() {
  const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      const method = init?.method ?? "GET";
      const body = init?.body ? JSON.parse(String(init.body)) : undefined;
      calls.push({ url, method, body });
      if (url.includes("/meta-bible/structure")) return json({ books: fixtureBooks });
      if (url.includes("/auth/me")) {
        return json({ userId: 9, email: "m@b.c", displayName: "Max", roles: ["Maintainer"] });
      }
      if (url.includes("/profiles")) {
        return json([
          usable
            ? profile
            : { ...profile, usable: false, unusableReason: "Kein Schlüssel", keyStatus: "missing" },
        ]);
      }
      if (url.endsWith("/speakers/ai/runs/estimate")) {
        const answer = estimateOf(body);
        return typeof answer === "number" ? json({}, answer) : json(answer);
      }
      if (url.includes("/speakers/ai/proposals")) {
        return json({ proposals: [], speakers: [], total: 0, pending: 0, page: 1, pageSize: 20 });
      }
      if (url.includes("/report")) return json(reportData);
      if (url.endsWith("/speakers/ai/runs")) {
        if (startAnswer.status === 202) runs = [run({ id: 8, status: "running" })];
        return json(startAnswer.body, startAnswer.status);
      }
      const action = /agent-runs\/(\d+)\/(cancel|resume)$/.exec(url);
      if (action) {
        runs = [run({ status: action[2] === "cancel" ? "cancelled" : "queued" })];
        return json(runs[0]);
      }
      const one = /agent-runs\/(\d+)$/.exec(url);
      if (one) return json(runs.find((r) => r.id === Number(one[1])));
      if (url.includes("/agent-runs")) return json({ runs });
      return json({}, 404);
    }),
  );
}

function show() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter([{ path: "/edit/speakers", element: <SpeakerReviewPage /> }], {
    initialEntries: ["/edit/speakers"],
  });
  render(
    <QueryClientProvider client={client}>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  return client;
}

const starts = () =>
  calls.filter((c) => c.method === "POST" && c.url.endsWith("/speakers/ai/runs"));
const estimates = () => calls.filter((c) => c.url.endsWith("/runs/estimate"));
const dialog = () => within(screen.getByRole("dialog"));
const submit = () => dialog().getByRole("button", { name: "Lauf starten" });

async function openDialog() {
  await userEvent.click(await screen.findByRole("button", { name: "KI-Lauf starten …" }));
}

const choose = (label: RegExp, value: string) =>
  userEvent.selectOptions(dialog().getByRole("combobox", { name: label }), value);

beforeEach(async () => {
  await i18n.changeLanguage("de");
  speakerAiAgentChoice.reset();
  calls = [];
  runs = [];
  reportData = report();
  usable = true;
  estimateOf = () => estimate;
  startAnswer = { status: 202, body: run({ id: 8, status: "queued" }) };
  stubFetch();
});
afterEach(() => {
  renders.clear();
  vi.unstubAllGlobals();
});

describe("SpeakerAiTab: start", () => {
  it("is the first tab, says that there was no run and starts nothing by itself", async () => {
    show();
    expect(await screen.findByText("Noch kein KI-Lauf.")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "KI-Vorschläge" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    await openDialog();
    await dialog().findByTestId("speaker-estimate");
    expect(submit()).toBeEnabled();
    expect(starts()).toEqual([]);
  });

  it("preselects the calibration when the model needs one and keeps the switch off", async () => {
    estimateOf = (body) => ({ ...estimate, calibrationNeeded: body.selection === "gaps" });
    show();
    await openDialog();
    await waitFor(() =>
      expect(dialog().getByRole("combobox", { name: /Auswahl/ })).toHaveValue("calibration"),
    );
    expect(
      await dialog().findByText("Dieses Modell ist noch nicht kalibriert."),
    ).toBeInTheDocument();
    expect(dialog().queryByRole("combobox", { name: /Buch/ })).toBeNull();

    await choose(/Auswahl/, "gaps");
    const ignore = await dialog().findByRole("switch", {
      name: "Ohne bestandene Kalibrierung starten",
    });
    expect(submit()).toBeDisabled();
    await userEvent.click(ignore);
    expect(submit()).toBeEnabled();

    // another model: the switch is off again
    await choose(/Modell/, "model-b");
    await waitFor(() => expect(estimates().at(-1)?.body?.model).toBe("model-b"));
    await waitFor(() =>
      expect(
        dialog().getByRole("switch", { name: "Ohne bestandene Kalibrierung starten" }),
      ).toHaveAttribute("aria-checked", "false"),
    );
    expect(submit()).toBeDisabled();

    // and another selection
    await userEvent.click(dialog().getByRole("switch", { name: /Ohne bestandene/ }));
    await choose(/Auswahl/, "uncertain");
    estimateOf = () => ({ ...estimate, calibrationNeeded: true });
    await choose(/Auswahl/, "gaps");
    await waitFor(() =>
      expect(dialog().getByRole("switch", { name: /Ohne bestandene/ })).toHaveAttribute(
        "aria-checked",
        "false",
      ),
    );

    await userEvent.click(dialog().getByRole("switch", { name: /Ohne bestandene/ }));
    await userEvent.click(submit());
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(starts()).toHaveLength(1);
    expect(starts()[0]?.body).toEqual({
      selection: "gaps",
      profile: "test",
      model: "model-b",
      withoutCalibration: true,
    });
  });

  it("goes to the calibration with its button", async () => {
    estimateOf = (body) => ({ ...estimate, calibrationNeeded: body.selection === "gaps" });
    show();
    await openDialog();
    await dialog().findByTestId("speaker-estimate");
    await choose(/Auswahl/, "gaps");
    await userEvent.click(await dialog().findByRole("button", { name: "Zuerst kalibrieren" }));
    expect(dialog().getByRole("combobox", { name: /Auswahl/ })).toHaveValue("calibration");
    expect(starts()).toEqual([]);
  });

  it("asks an estimate for every selection and only starts with a current one", async () => {
    show();
    await openDialog();
    await dialog().findByTestId("speaker-estimate");

    await choose(/Auswahl/, "uncertain");
    await waitFor(() => expect(estimates().at(-1)?.body?.selection).toBe("uncertain"));
    await choose(/Buch/, "1");
    await userEvent.click(dialog().getByRole("switch", { name: /Auch abgelehnte/ }));
    await userEvent.type(dialog().getByRole("spinbutton", { name: /Höchstens/ }), "25");
    // typing: the shown estimate is outdated at once
    expect(submit()).toBeDisabled();
    await waitFor(() => expect(submit()).toBeEnabled());
    expect(estimates().at(-1)?.body).toEqual({
      selection: "uncertain",
      profile: "test",
      bibleBookId: 1,
      limit: 25,
      askAgain: true,
    });
    expect(estimates().filter((c) => c.body?.limit === 2)).toEqual([]);

    await choose(/Auswahl/, "range");
    expect(submit()).toBeDisabled();
    for (const [name, value] of [
      ["Von Kapitel", "1"],
      ["Von Vers", "2"],
      ["Bis Kapitel", "1"],
      ["Bis Vers", "5"],
    ] as const) {
      await userEvent.type(dialog().getByRole("spinbutton", { name }), value);
    }
    await waitFor(() => expect(submit()).toBeEnabled());
    expect(estimates().at(-1)?.body).toMatchObject({
      selection: "range",
      bibleBookId: 1,
      fromChapter: 1,
      fromVerse: 2,
      toChapter: 1,
      toVerse: 5,
    });

    await choose(/Auswahl/, "calibration");
    await waitFor(() => expect(submit()).toBeEnabled());
    expect(estimates().at(-1)?.body).toEqual({ selection: "calibration", profile: "test" });
    expect(starts()).toEqual([]);
  });

  it("says that the price is unknown instead of 0 and shows the calibration and caps", async () => {
    estimateOf = () => ({
      ...estimate,
      estimatedCostUsd: undefined,
      exceedsCap: true,
      calibration,
      warnings: ["No prices configured for model 'x'", "Ihr Schlüssel wurde abgelehnt."],
    });
    show();
    await openDialog();
    const shown = await dialog().findByTestId("speaker-estimate");
    expect(shown).toHaveTextContent("Preis unbekannt");
    expect(shown).not.toHaveTextContent("0,00");
    expect(shown).not.toHaveTextContent("No prices");
    expect(shown).toHaveTextContent("Ihr Schlüssel wurde abgelehnt.");
    expect(shown).toHaveTextContent("Die Schätzung liegt über der Grenze.");
    expect(
      dialog().getByText(/Nicht bestanden am .*: 94,9\s*% Übereinstimmung/),
    ).toBeInTheDocument();
  });

  it("does not start when nothing is left", async () => {
    estimateOf = () => 404;
    show();
    await openDialog();
    expect(
      await dialog().findByText("In dieser Auswahl ist nichts mehr offen."),
    ).toBeInTheDocument();
    expect(submit()).toBeDisabled();
  });

  it("does not ask or start without a key", async () => {
    usable = false;
    show();
    await openDialog();
    expect(
      await dialog().findByRole("link", { name: "Schlüssel hinterlegen" }),
    ).toBeInTheDocument();
    expect(submit()).toBeDisabled();
    expect(estimates()).toEqual([]);
  });

  it("sends one request for a double click and gives the focus back", async () => {
    show();
    await openDialog();
    await dialog().findByTestId("speaker-estimate");
    await userEvent.dblClick(submit());
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(starts()).toHaveLength(1);
    expect(screen.getByRole("button", { name: "KI-Lauf starten …" })).toHaveFocus();
    expect(await screen.findByTestId("speaker-run")).toBeInTheDocument();
  });

  it.each([
    [409, {}, "Es läuft bereits ein Sprecher-Lauf."],
    [
      400,
      { errors: { generalErrors: ["calibrationNeeded: run a calibration"] } },
      "Für dieses Modell fehlt eine bestandene Kalibrierung.",
    ],
  ])("says why the start was refused (%i)", async (status, body, text) => {
    startAnswer = { status, body };
    show();
    await openDialog();
    await dialog().findByTestId("speaker-estimate");
    const before = estimates().length;
    await userEvent.click(submit());
    expect(await dialog().findByText(text)).toBeInTheDocument();
    await waitFor(() => expect(estimates().length).toBeGreaterThan(before));
    expect(starts()).toHaveLength(1);
  });
});

describe("SpeakerAiTab: run and report", () => {
  it("shows progress and cancels", async () => {
    runs = [run({ status: "running", estimatedCostUsd: undefined })];
    show();
    const card = within(await screen.findByTestId("speaker-run"));
    expect(await card.findByText("8 von 17 Stellen")).toBeInTheDocument();
    expect(card.getByRole("progressbar")).toHaveAttribute("value", "8");
    expect(card.getByText(/Preis unbekannt/)).toBeInTheDocument();
    expect(card.queryByTestId("speaker-run-report")).toBeNull();
    expect(card.getByText(/Sprecher · 1\. Mose/)).toBeInTheDocument();
    await userEvent.click(card.getByRole("button", { name: "Abbrechen" }));
    expect(await screen.findByText("Abgebrochen")).toBeInTheDocument();
    expect(calls.some((c) => c.url.endsWith("/agent-runs/7/cancel"))).toBe(true);
  });

  it("shows of the status note only what the report does not say", async () => {
    runs = [
      run({
        status: "budget-exceeded",
        statusNote:
          "Proposed 12 speeches in 17 passages, 2 unknown, 1 refused, 1 passages not answered. Stopped before 1:4:1: the next call would exceed a cap.",
      }),
    ];
    show();
    await screen.findByTestId("speaker-run-report");
    expect(screen.getByText(/^Stopped before 1:4:1/)).toBeInTheDocument();
    expect(screen.queryByText(/Proposed 12 speeches/)).toBeNull();
  });

  it("shows no status note that only repeats the report", async () => {
    runs = [
      run({
        statusNote:
          "Calibrated 100 of 100 verses: 94.9 % agreement, 1.6 % unknown, not passed, 0 passages not answered.",
      }),
    ];
    show();
    await screen.findByTestId("speaker-run-report");
    expect(screen.queryByText(/Calibrated 100/)).toBeNull();
  });

  it("resumes a cancelled run", async () => {
    runs = [run({ status: "cancelled", statusNote: "Cancelled." })];
    show();
    await userEvent.click(await screen.findByRole("button", { name: "Fortsetzen" }));
    await waitFor(() =>
      expect(calls.some((c) => c.url.endsWith("/agent-runs/7/resume"))).toBe(true),
    );
  });

  it("asks for a higher cap before it resumes a stopped run", async () => {
    runs = [run({ status: "budget-exceeded", maxTokens: 100 })];
    show();
    await screen.findByText("Kostengrenze erreicht");
    await userEvent.click(screen.getByRole("button", { name: "Fortsetzen" }));
    expect(calls.some((c) => c.url.endsWith("/resume"))).toBe(false);
    await userEvent.type(screen.getByRole("spinbutton", { name: /Token/ }), "5000");
    await userEvent.click(screen.getByRole("button", { name: /fortsetzen/i }));
    await waitFor(() =>
      expect(calls.find((c) => c.url.endsWith("/resume"))?.body).toEqual({ maxTokens: 5000 }),
    );
  });

  it("reports open passages with links into the editor", async () => {
    runs = [run()];
    show();
    const shown = within(await screen.findByTestId("speaker-run-report"));
    expect(shown.getByText("Vorgeschlagen: 12, unklar: 2, verworfen: 1")).toBeInTheDocument();
    expect(shown.getByRole("link", { name: "1. Mose 3,2" })).toHaveAttribute(
      "href",
      "/bible/1/3?speakers=2#v2",
    );
    expect(shown.getByRole("link", { name: "1. Mose 4,1–3" })).toHaveAttribute(
      "href",
      "/bible/1/4?speakers=1#v1",
    );
    expect(shown.getByText("Vermutet: Petrus")).toBeInTheDocument();
    expect(shown.getByText("HTTP 500")).toBeInTheDocument();
  });

  it("reports a calibration with its numbers and differences", async () => {
    runs = [run({ scope: "speakers" })];
    reportData = report({
      selection: "calibration",
      items: [],
      calibration: {
        ...calibration,
        differences: [
          {
            kind: "wrong",
            bibleBookId: 1,
            chapter: 3,
            verse: 9,
            from: 1,
            to: 2,
            words: "אַיֶּכָּה",
            expected: 5,
            answer: "narrator",
            reason: "<b>x</b>",
          },
        ],
      },
    });
    show();
    const shown = within(await screen.findByTestId("speaker-run-report"));
    expect(shown.getByText(/Übereinstimmung mit der Quelle: 94,9\s*%/)).toBeInTheDocument();
    expect(shown.getByText("Nicht bestanden")).toBeInTheDocument();
    expect(shown.getByText("165 von 173")).toBeInTheDocument();
    expect(shown.getByText("Quelle: Petrus")).toBeInTheDocument();
    expect(shown.getByText("KI: Erzähler")).toBeInTheDocument();
    expect(shown.getByText("<b>x</b>")).toBeInTheDocument();
    expect(shown.getByText(/die selbst Fehler enthält/)).toBeInTheDocument();
    expect(shown.getByRole("link", { name: "1. Mose 3,9" })).toHaveAttribute(
      "href",
      "/bible/1/3?speakers=9#v9",
    );
  });

  it("renders no report row again when the report is polled", async () => {
    runs = [run()];
    const client = show();
    await screen.findByTestId("speaker-run-report");
    await screen.findByRole("link", { name: "1. Mose 3,2" });
    renders.clear();
    reportData = report({ proposed: 13 });
    await client.refetchQueries({ queryKey: ["speakers", "ai"] });
    await screen.findByText("Vorgeschlagen: 13, unklar: 2, verworfen: 1");
    expect([...renders.keys()]).toEqual([]);
  });
});
