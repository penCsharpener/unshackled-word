import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type * as ButtonModule from "@/components/Button";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type {
  GetSpeakerChapterResponse,
  OpenSpeakersResponse,
  SpeakerProposalReviewItem,
} from "@/lib/bible/types";
import { fixtureBooks, fixtureChapterWords } from "@/test/fixtures/bibleStructure";
import { SpeakerReviewPage } from "./SpeakerReviewPage";

/** Renders of the accept button of every row. */
const renders = vi.hoisted(() => new Map<number, number>());
vi.mock("@/components/Button", async (original) => {
  const actual = await original<typeof ButtonModule>();
  return {
    ...actual,
    Button: (props: ButtonModule.ButtonProps & { "data-proposal"?: number }) => {
      const id = props["data-proposal"];
      if (id !== undefined && props.variant === "primary") {
        renders.set(id, (renders.get(id) ?? 0) + 1);
      }
      return actual.Button(props);
    },
  };
});

const jesus = { id: 1, key: "jesus", nameDe: "Jesus", nameEn: "Jesus" };
const peter = { id: 5, key: "peter", nameDe: "Petrus", nameEn: "Peter", colorRank: 3 };

const item = (over: Partial<SpeakerProposalReviewItem> = {}): SpeakerProposalReviewItem => ({
  id: 11,
  bibleBookId: 1,
  chapter: 1,
  from: { verse: 1, position: 1 },
  to: { verse: 1, position: 1 },
  speakerId: 5,
  narrator: false,
  reset: false,
  state: "pending",
  createdAt: "2026-12-26T09:00:00Z",
  authorUserId: 2,
  authorDisplayName: "Berta",
  stale: false,
  words: [
    {
      verse: 1,
      position: 1,
      text: "λόγος",
      before: { speakerId: 1, origin: "source" },
      after: { speakerId: 5, origin: "own" },
    },
  ],
  ...over,
});

const chapter = (speakerId: number): GetSpeakerChapterResponse => ({
  bibleBookId: 1,
  chapter: 1,
  speakers: [jesus, peter],
  german: [{ verse: 1, from: 1, to: 2, speakerId, origin: "source" }],
  original: [{ verse: 1, from: 1, to: 1, speakerId, origin: "source" }],
});

const open: OpenSpeakersResponse = {
  passages: [{ bibleBookId: 1, chapter: 3, fromVerse: 2, toVerse: 4, words: 9, candidates: [5] }],
  total: 1,
  page: 1,
  pageSize: 50,
  staleTags: [
    {
      bibleBookId: 1,
      chapter: 1,
      verse: 2,
      position: 3,
      occurrence: 0,
      problem: "gone",
      updatedAt: "2026-12-26T09:00:00Z",
    },
  ],
  staleTagCount: 1,
  report: [],
  speakers: [peter],
};

interface Sent {
  url: string;
  method: string;
  body?: unknown;
}

let roles: string[] | undefined;
let items: SpeakerProposalReviewItem[] = [];
let openData = open;
let failing = false;
let acceptStatus = 200;
let calls: Sent[] = [];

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
        return roles
          ? json({ userId: 9, email: "m@b.c", displayName: "Max", roles })
          : new Response("", { status: 401 });
      }
      if (url.includes("chapterWords")) return json(fixtureChapterWords);
      if (url.includes("chapterOriginals")) {
        return json({
          bibleBookId: 1,
          chapter: 1,
          language: "hebrew",
          verses: [{ verse: 1, words: [{ id: 1, position: 1, original: "בְּרֵאשִׁית" }], links: [] }],
        });
      }
      if (url.includes("/preview")) return json({ before: chapter(1), after: chapter(5) });
      if (url.includes("/maintainer/speakers/open")) {
        return failing ? json({}, 500) : json(openData);
      }
      const decided = /proposals\/(\d+)\/(accept|reject)$/.exec(url);
      if (decided) {
        if (decided[2] === "accept" && acceptStatus !== 200) {
          items = items.map((p) => (p.id === Number(decided[1]) ? { ...p, stale: true } : p));
          return json({}, acceptStatus);
        }
        items = items.map((p) =>
          p.id === Number(decided[1])
            ? {
                ...p,
                state: decided[2] === "accept" ? "accepted" : "rejected",
                reason: body?.reason,
                decidedByDisplayName: "Max",
              }
            : p,
        );
        return json({});
      }
      if (url.includes("/maintainer/speakers/proposals")) {
        return failing
          ? json({}, 500)
          : json({
              proposals: items,
              speakers: [jesus, peter],
              total: items.length,
              pending: items.filter((p) => p.state === "pending").length,
              page: 1,
              pageSize: 20,
            });
      }
      return json({}, 404);
    }),
  );
}

function show(entry = "/edit/speakers?tab=proposals") {
  const router = createMemoryRouter(
    [
      { path: "/edit/speakers", element: <SpeakerReviewPage /> },
      { path: "/login", element: <p>Anmeldeseite</p> },
    ],
    { initialEntries: [entry] },
  );
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
}

const button = (name: string) => screen.getByRole("button", { name });
const row = (id: number) =>
  within(document.querySelector<HTMLElement>(`[data-proposal-id="${id}"]`) as HTMLElement);
const requests = (part: string) => calls.filter((c) => c.url.includes(part));

beforeEach(async () => {
  await i18n.changeLanguage("de");
  roles = ["Maintainer"];
  items = [
    item(),
    item({ id: 12, from: { verse: 2, position: 1 }, to: { verse: 2, position: 1 } }),
  ];
  openData = open;
  failing = false;
  acceptStatus = 200;
  calls = [];
  stubFetch();
});
afterEach(() => {
  renders.clear();
  vi.unstubAllGlobals();
});

describe("SpeakerReviewPage", () => {
  it("sends anonymous users to the login and refuses ordinary ones", async () => {
    roles = undefined;
    show();
    expect(await screen.findByText("Anmeldeseite")).toBeInTheDocument();
    expect(requests("maintainer")).toEqual([]);
  });

  it("refuses ordinary users", async () => {
    roles = ["User"];
    show();
    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(requests("maintainer")).toEqual([]);
  });

  it("loads the comparison only when opened and names the speakers", async () => {
    show();
    await screen.findByText("2 offen");
    expect(requests("/preview")).toEqual([]);
    expect(row(11).getByText("Vorher: Jesus → Nachher: Petrus")).toBeInTheDocument();
    await userEvent.click(row(11).getByRole("button", { name: "Vergleich zeigen" }));
    const after = await row(11).findByRole("region", { name: "Nachher" });
    expect(within(after).getAllByText("[Petrus]")).toHaveLength(2);
    expect(
      within(row(11).getByRole("region", { name: "Vorher" })).getAllByText("[Jesus]"),
    ).toHaveLength(2);
    expect(after.querySelector('[dir="rtl"] [data-speaker]')).not.toBeNull();
    expect(requests("/preview")).toHaveLength(1);
  });

  it("accepts a suggestion and shows the decided one", async () => {
    show();
    await screen.findByText("2 offen");
    await userEvent.click(button("Annehmen: 1. Mose 1,1"));
    expect(await screen.findByText("Vorschlag angenommen.")).toBeInTheDocument();
    expect(await screen.findByText("1 offen")).toBeInTheDocument();
    expect(row(11).getByText(/Entschieden von Max/)).toBeInTheDocument();
  });

  it("rejects only with a reason and renders no other row while typing and deciding", async () => {
    show();
    await screen.findByText("2 offen");
    const other = renders.get(12);
    await userEvent.click(button("Ablehnen: 1. Mose 1,1"));
    await userEvent.click(button("Ablehnung senden"));
    expect(screen.getByRole("alert")).toHaveTextContent("Bitte eine Begründung angeben.");
    expect(requests("/reject")).toEqual([]);
    await userEvent.type(screen.getByRole("textbox", { name: /Begründung/ }), "Nein");
    expect(renders.get(12)).toBe(other);
    await userEvent.click(button("Ablehnung senden"));
    expect(await screen.findByText("Vorschlag abgelehnt.")).toBeInTheDocument();
    expect(await screen.findByText("Begründung: Nein")).toBeInTheDocument();
    expect(requests("/reject")[0]?.body).toEqual({ reason: "Nein" });
    expect(renders.get(12)).toBe(other);
  });

  it("does not accept a stale suggestion", async () => {
    items = [item({ stale: true })];
    show();
    await screen.findByText("Veraltet");
    expect(button("Annehmen: 1. Mose 1,1")).toBeDisabled();
    expect(button("Ablehnen: 1. Mose 1,1")).toBeEnabled();
  });

  it("marks a suggestion that became stale meanwhile", async () => {
    acceptStatus = 409;
    show();
    await screen.findByText("2 offen");
    await userEvent.click(button("Annehmen: 1. Mose 1,1"));
    expect(await screen.findByText("Veraltet")).toBeInTheDocument();
    await waitFor(() => expect(button("Annehmen: 1. Mose 1,1")).toBeDisabled());
  });

  it("says when there is nothing", async () => {
    items = [];
    openData = { ...open, passages: [], total: 0, staleTags: [], staleTagCount: 0 };
    show();
    expect(await screen.findByText("Es gibt noch keine Vorschläge.")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("tab", { name: "Offen" }));
    expect(await screen.findByText("Keine Stelle ist offen.")).toBeInTheDocument();
    expect(screen.getByText(/speaker-source/)).toBeInTheDocument();
  });

  it.each([
    ["?tab=proposals", "Die Vorschläge konnten nicht geladen werden."],
    ["?tab=open", "Die offenen Stellen konnten nicht geladen werden."],
  ])("reports a load error (%s)", async (query, text) => {
    failing = true;
    show(`/edit/speakers${query}`);
    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it("links open passages to the editor of the verse", async () => {
    show("/edit/speakers?tab=open");
    const link = await screen.findByRole("link", { name: "1. Mose 3,2–4" });
    expect(link).toHaveAttribute("href", "/bible/1/3?speakers=2#v2");
    expect(screen.getByText("Kandidaten: Petrus")).toBeInTheDocument();
    expect(screen.getByText("Das Wort gibt es nicht mehr.")).toBeInTheDocument();
  });

  it("adds up the counts of the report", async () => {
    const counts = {
      sourceWords: 10,
      aligned: 9,
      withSpeaker: 8,
      filled: 1,
      open: 2,
      spansKept: 3,
      spansCorrected: 4,
      spansOpened: 5,
    };
    openData = {
      ...open,
      report: [
        { bibleBookId: 1, ...counts },
        { bibleBookId: 2, ...counts },
      ],
    };
    show("/edit/speakers?tab=open");
    expect(await screen.findByText("20")).toBeInTheDocument();
  });
});
