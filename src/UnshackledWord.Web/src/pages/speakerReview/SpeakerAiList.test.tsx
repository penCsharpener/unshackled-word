import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ComponentProps } from "react";
import { createMemoryRouter, type Link, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { SpeakerRunProposal } from "@/lib/speakerAi/api";
import { fixtureBooks } from "@/test/fixtures/bibleStructure";
import { SpeakerReviewPage } from "../SpeakerReviewPage";

/** Renders of the reference link of every row, by the id of the row's first verse. */
const renders = vi.hoisted(() => new Map<string, number>());
vi.mock("react-router", async (original) => {
  const actual = await original<Record<string, unknown>>();
  const Real = actual.Link as typeof Link;
  return {
    ...actual,
    Link: (props: ComponentProps<typeof Link>) => {
      const to = String(props.to);
      if ("data-row-link" in props) renders.set(to, (renders.get(to) ?? 0) + 1);
      return <Real {...props} />;
    },
  };
});

const speakers = [
  { id: 1, key: "jesus", nameDe: "Jesus", nameEn: "Jesus" },
  { id: 5, key: "peter", nameDe: "Petrus", nameEn: "Peter", colorRank: 1 },
  { id: 6, key: "pharisees", nameDe: "Pharisäer", nameEn: "Pharisees", colorRank: 2 },
];

const item = (id: number, over: Partial<SpeakerRunProposal> = {}): SpeakerRunProposal => ({
  id,
  runId: 7,
  model: "model-a",
  bibleBookId: 1,
  chapter: 3,
  kind: "speaker",
  speakerId: 5,
  confidence: "high",
  reason: `Reason ${id}`,
  state: "pending",
  stale: false,
  words: [
    {
      verse: id,
      position: 1,
      text: `w${id}`,
      after: { speakerId: 5, origin: "own" },
    },
  ],
  createdAt: "2026-12-26T09:00:00Z",
  ...over,
});

interface Sent {
  url: string;
  method: string;
  body?: Record<string, unknown>;
}

let calls: Sent[] = [];
let items: SpeakerRunProposal[] = [];
let total: number | undefined;
let statusOf: (id: number) => string;
let runStatus = "completed";

const run = () => ({
  id: 7,
  profile: "test",
  model: "model-a",
  promptVersion: "speaker-tag-v1",
  book: 1,
  fromRefId: 1,
  toRefId: 2,
  mode: "speaker-tag",
  scope: "speakers:1",
  status: runStatus,
  inputTokens: 1,
  cachedInputTokens: 0,
  outputTokens: 1,
  costUsd: 0,
  cacheRate: 0,
  createdAt: "2026-12-26T09:00:00Z",
  packages: 1,
  packagesCompleted: 1,
  packagesFailed: 0,
  proposedVerses: 0,
  flaggedVerses: 0,
  openProposals: 0,
  active: false,
});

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
      if (url.endsWith("/proposals/decide")) {
        const results = (body.ids as number[]).map((id) => ({ id, status: statusOf(id) }));
        const gone = results.filter((r) => r.status !== "stale").map((r) => r.id);
        items = items
          .filter((i) => !gone.includes(i.id))
          .map((i) => (results.some((r) => r.id === i.id) ? { ...i, stale: true } : i));
        return json({ results, pending: items.length });
      }
      if (url.includes("/speakers/ai/proposals?")) {
        return json({
          proposals: items,
          speakers,
          total: total ?? items.length,
          pending: items.length,
          page: 1,
          pageSize: 20,
        });
      }
      if (url.includes("/report")) {
        return json({
          runId: 7,
          selection: "gaps",
          passages: 1,
          answered: 1,
          failed: 0,
          words: 1,
          proposed: 1,
          unknown: 0,
          invalid: 0,
          same: 0,
          overtaken: 0,
          review: { pending: 1, accepted: 0, changed: 0, rejected: 0, superseded: 0 },
          items: [],
          speakers: [],
        });
      }
      if (/agent-runs\/7$/.test(url)) return json(run());
      if (url.includes("agent-runs")) return json({ runs: [run()] });
      return json({});
    }),
  );
}

function show(search = "") {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter([{ path: "/edit/speakers", element: <SpeakerReviewPage /> }], {
    initialEntries: [`/edit/speakers${search}`],
  });
  render(
    <QueryClientProvider client={client}>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  return { client, router };
}

const lists = () => calls.filter((c) => c.url.includes("/speakers/ai/proposals?"));
const decisions = () => calls.filter((c) => c.url.endsWith("/decide")).map((c) => c.body);
const button = (name: string) => screen.getByRole("button", { name });
const link = (verse: number) => screen.getByRole("link", { name: `1. Mose 3,${verse}` });

beforeEach(async () => {
  await i18n.changeLanguage("de");
  calls = [];
  items = [item(1), item(2), item(3)];
  total = undefined;
  statusOf = () => "ok";
  runStatus = "completed";
  stubFetch();
});
afterEach(() => vi.unstubAllGlobals());

describe("SpeakerAiList", () => {
  it("accepts one, moves the focus on and renders no other row", async () => {
    show();
    await screen.findByRole("link", { name: "1. Mose 3,3" });
    await screen.findByTestId("speaker-run-report");
    renders.clear();
    await userEvent.click(button("Annehmen: 1. Mose 3,1, ab Wort 1"));
    await waitFor(() => expect(screen.queryByText("Begründung der KI: Reason 1")).toBeNull());
    expect(decisions()).toEqual([{ ids: [1], action: "accept" }]);
    expect(screen.getByText("Vorschlag angenommen.")).toBeInTheDocument();
    expect(link(2)).toHaveFocus();
    expect(renders.has("/bible/1/3#v2")).toBe(false);
    expect(renders.has("/bible/1/3#v3")).toBe(false);
  });

  it("changes to another speaker and to the narrator", async () => {
    show();
    await screen.findByRole("link", { name: "1. Mose 3,3" });
    await userEvent.click(button("Ändern: 1. Mose 3,1, ab Wort 1"));
    expect(button("Übernehmen")).toBeDisabled();
    await userEvent.click(screen.getByRole("radio", { name: "Pharisäer" }));
    expect(screen.getByRole("link", { name: "Bereich im Reader ändern" })).toHaveAttribute(
      "href",
      "/bible/1/3?speakers=1#v1",
    );
    await userEvent.click(button("Übernehmen"));
    await screen.findByText("Sprecher gespeichert.");
    await userEvent.click(button("Ändern: 1. Mose 3,2, ab Wort 1"));
    await userEvent.click(screen.getByRole("radio", { name: "Erzähler" }));
    await userEvent.click(button("Übernehmen"));
    await waitFor(() => expect(decisions()).toHaveLength(2));
    expect(decisions()).toEqual([
      { ids: [1], action: "change", speakerId: 6 },
      { ids: [2], action: "change", narrator: true },
    ]);
  });

  it("tells the speeches of one verse apart and gives the choice no colours", async () => {
    const at = (id: number, position: number) =>
      item(id, {
        words: [{ verse: 1, position, text: "w", after: { speakerId: 5, origin: "own" } }],
      });
    items = [at(1, 2), at(2, 9)];
    show();
    await userEvent.click(
      await screen.findByRole("button", { name: "Ändern: 1. Mose 3,1, ab Wort 9" }),
    );
    expect(button("Annehmen: 1. Mose 3,1, ab Wort 2")).toBeEnabled();
    const speaker = screen.getByRole("radio", { name: "Petrus" });
    expect(speaker.querySelector(".speaker-dot")).toBeNull();
  });

  it("rejects the last row and then focuses the heading", async () => {
    items = [item(1)];
    show();
    await screen.findByRole("link", { name: "1. Mose 3,1" });
    await userEvent.click(button("Ablehnen: 1. Mose 3,1, ab Wort 1"));
    expect(await screen.findByText("Vorschlag abgelehnt.")).toBeInTheDocument();
    expect(decisions()).toEqual([{ ids: [1], action: "reject" }]);
    expect(screen.getByRole("heading", { name: "Antworten der KI" })).toHaveFocus();
    expect(await screen.findByText("Kein Vorschlag wartet auf Prüfung.")).toBeInTheDocument();
  });

  it("decides several with one stale and keeps that one with its reason", async () => {
    statusOf = (id) => (id === 2 ? "stale" : "ok");
    show();
    await screen.findByRole("link", { name: "1. Mose 3,3" });
    renders.clear();
    await userEvent.click(
      screen.getByRole("checkbox", { name: "Auswählen: 1. Mose 3,1, ab Wort 1" }),
    );
    expect([...renders.keys()]).toEqual(["/bible/1/3#v1"]);
    await userEvent.click(screen.getByRole("checkbox", { name: "Alle auf dieser Seite" }));
    expect(screen.getByText("3 ausgewählt")).toBeInTheDocument();
    await userEvent.click(button("Auswahl annehmen"));
    expect(await screen.findByText("2 angenommen, 1 nicht möglich")).toBeInTheDocument();
    expect(
      screen.getByText("1. Mose 3,2, ab Wort 1: Die Stelle wurde inzwischen geändert."),
    ).toBeInTheDocument();
    expect(decisions()).toEqual([{ ids: [1, 2, 3], action: "accept" }]);
    expect(await screen.findByText("Veraltet")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Annehmen: 1. Mose 3,2, ab Wort 1" })).toBeNull();
    expect(
      screen.queryByRole("checkbox", { name: "Auswählen: 1. Mose 3,2, ab Wort 1" }),
    ).toBeNull();
    expect(button("Ablehnen: 1. Mose 3,2, ab Wort 1")).toBeEnabled();
    expect(screen.getByRole("link", { name: "Bereich im Reader ändern" })).toBeInTheDocument();
  });

  it("asks before it rejects several", async () => {
    show();
    await screen.findByRole("link", { name: "1. Mose 3,3" });
    await userEvent.click(screen.getByRole("checkbox", { name: "Alle auf dieser Seite" }));
    await userEvent.click(button("Auswahl ablehnen"));
    expect(decisions()).toEqual([]);
    const dialog = within(screen.getByRole("dialog", { hidden: true }));
    await userEvent.click(dialog.getByRole("button", { name: "Auswahl ablehnen", hidden: true }));
    expect(await screen.findByText("3 abgelehnt, 0 nicht möglich")).toBeInTheDocument();
    expect(decisions()).toEqual([{ ids: [1, 2, 3], action: "reject" }]);
  });

  it("says when somebody else decided first", async () => {
    statusOf = () => "notPending";
    show();
    await screen.findByRole("link", { name: "1. Mose 3,3" });
    await userEvent.click(button("Annehmen: 1. Mose 3,1, ab Wort 1"));
    expect(
      await screen.findByText("1. Mose 3,1, ab Wort 1: Bereits entschieden."),
    ).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText("Begründung der KI: Reason 1")).toBeNull());
  });

  it("offers no decision for a passage without an answer and shows a reason as text", async () => {
    items = [
      item(1, {
        kind: "unknown",
        state: undefined,
        speakerId: undefined,
        confidence: undefined,
        name: "Peter",
        suggestedSpeakerId: 5,
        reason: "<b>x</b>",
      }),
    ];
    const { router } = show("?state=unknown");
    expect(await screen.findByText("Begründung der KI: <b>x</b>")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Annehmen|Ablehnen|Ändern/ })).toBeNull();
    expect(screen.queryByRole("checkbox")).toBeNull();
    expect(screen.getByText("Vermutet: Petrus")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Im Reader zuordnen" })).toHaveAttribute(
      "href",
      "/bible/1/3?speakers=1#v1",
    );
    expect(lists().at(-1)?.url).toContain("state=unknown");
    expect(router.state.location.search).toBe("?state=unknown");
  });

  it("keeps filters and page in the URL and starts at page 1 with a new filter", async () => {
    total = 45;
    const { router } = show("?page=2&confidence=low");
    await screen.findByRole("link", { name: "1. Mose 3,3" });
    expect(lists().at(-1)?.url).toContain("state=pending&page=2&pageSize=20&confidence=low");
    await userEvent.selectOptions(screen.getByRole("combobox", { name: /Buch/ }), "1");
    await waitFor(() => expect(router.state.location.search).toBe("?confidence=low&book=1"));
    await userEvent.selectOptions(screen.getByRole("combobox", { name: /Stand/ }), "decided");
    await waitFor(() => expect(lists().at(-1)?.url).toContain("state=decided"));
    await userEvent.selectOptions(screen.getByRole("combobox", { name: /^Lauf/ }), "7");
    await waitFor(() => expect(lists().at(-1)?.url).toContain("runId=7"));
  });

  it("offers to load new proposals while a run is active", async () => {
    runStatus = "running";
    show();
    await screen.findByRole("link", { name: "1. Mose 3,3" });
    const before = lists().length;
    await userEvent.click(await screen.findByRole("button", { name: "Neue Vorschläge laden" }));
    await waitFor(() => expect(lists().length).toBeGreaterThan(before));
  });

  it("renders no row when the run is polled and only its own when a comparison opens", async () => {
    runStatus = "running";
    const { client } = show();
    await screen.findByRole("link", { name: "1. Mose 3,3" });
    renders.clear();
    await client.refetchQueries({ queryKey: ["maintainer", "agent"] });
    await client.refetchQueries({ queryKey: ["speakers", "ai"] });
    expect([...renders.keys()]).toEqual([]);
    await userEvent.click(button("Vergleich zeigen: 1. Mose 3,2, ab Wort 1"));
    expect([...renders.keys()]).toEqual(["/bible/1/3#v2"]);
  });
});
