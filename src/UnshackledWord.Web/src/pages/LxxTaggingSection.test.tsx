import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes, useParams } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { AgentRunRangeRequest } from "@/lib/agent/types";
import { lxxBulkAgentChoice, lxxBulkQueue } from "@/lib/lxxBulk/queue";
import { lxxBulkSelection } from "@/lib/lxxBulk/selection";
import { estimate, profiles, testQueryClient } from "@/test/agentFixtures";
import { fixtureStructure } from "@/test/fixtures/bibleStructure";
import { LxxTaggingSection } from "./LxxTaggingSection";

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

const chapter = (bibleBookId: number, c: number) => ({
  bibleBookId,
  chapter: c,
  units: 10,
  words: 300,
  aiTagged: 30,
  confirmed: 60,
});

function stubFetch() {
  const estimates: AgentRunRangeRequest[] = [];
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const key = `${init?.method ?? "GET"} ${
      String(input)
        .replace(/^\/api/, "")
        .split("?")[0]
    }`;
    if (key === "GET /maintainer/lxx/coverage")
      return json({ chapters: [chapter(1, 1), chapter(1, 2), chapter(1, 3), chapter(39, 1)] });
    if (key === "GET /meta-bible/structure") return json(fixtureStructure);
    if (key === "GET /maintainer/agent-runs/profiles") return json(profiles);
    if (key === "POST /maintainer/agent-runs/estimate") {
      const body = JSON.parse(String(init?.body)) as AgentRunRangeRequest;
      estimates.push(body);
      // Malachi has nothing left to tag: the server answers 404, which is no error here.
      return body.book === 39
        ? json({ message: "The range has no LXX words." }, 404)
        : json(estimate);
    }
    return new Response("", { status: 404 });
  });
  vi.stubGlobal("fetch", mock);
  return estimates;
}

function LxxPage() {
  const { bookId, chapter: c } = useParams();
  return <p>LXX-Seite {`${bookId} ${c}`}</p>;
}

function renderSection() {
  render(
    <QueryClientProvider client={testQueryClient()}>
      <MemoryRouter initialEntries={["/edit/maintainer"]}>
        <Routes>
          <Route path="/edit/maintainer" element={<LxxTaggingSection />} />
          <Route path="/edit/lxx/:bookId/:chapter" element={<LxxPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe("LxxTaggingSection", () => {
  beforeEach(async () => {
    await i18n.changeLanguage("de");
    lxxBulkSelection.clear();
    lxxBulkAgentChoice.reset();
  });
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it("navigation mode opens the chapter on the LXX review page", async () => {
    const user = userEvent.setup();
    stubFetch();
    renderSection();
    const cell = await screen.findByRole("button", {
      name: /^1\. Mose 2: 300 Wörter, 30 KI-getaggt/,
    });
    expect(cell).not.toHaveAttribute("aria-pressed");
    await user.click(cell);
    expect(await screen.findByText("LXX-Seite 1 2")).toBeInTheDocument();
  });

  it("selection mode: a book and a chapter become one run per block; a block with nothing to do is no error; open proposals are skipped by default", async () => {
    const user = userEvent.setup();
    const estimates = stubFetch();
    const enqueue = vi.spyOn(lxxBulkQueue, "enqueue").mockReturnValue(true);
    renderSection();
    await user.click(await screen.findByRole("button", { name: "Auswählen" }));
    await user.click(screen.getByRole("button", { name: "1. Mose: ganzes Buch auswählen" }));
    await user.click(screen.getByRole("button", { name: /^Maleachi 1:/ }));

    expect(screen.getByText("4 Kapitel ausgewählt · 2 Läufe")).toBeInTheDocument();
    expect(
      await screen.findByText(/1 Block hat nichts zu tun/, undefined, { timeout: 3000 }),
    ).toBeInTheDocument();
    expect(screen.queryByRole("alert")).toBeNull();
    expect(estimates).toEqual(
      expect.arrayContaining([
        expect.objectContaining({
          book: 1,
          fromChapter: 1,
          toChapter: 3,
          skipOpenProposals: true,
          mode: "lxx-tag",
        }),
        expect.objectContaining({
          book: 39,
          fromChapter: 1,
          toChapter: 1,
          skipOpenProposals: true,
        }),
      ]),
    );

    const start = screen.getByRole("button", { name: "1 Lauf starten" });
    await waitFor(() => expect(start).toBeEnabled());
    await user.click(start);
    expect(enqueue).toHaveBeenCalledWith(
      [{ book: 1, fromChapter: 1, toChapter: 3, units: 30 }],
      expect.objectContaining({ profile: "ollama-cloud", redoOpen: false }),
    );
  });

  it("the open-proposal switch drops the skip option from the requests", async () => {
    const user = userEvent.setup();
    const estimates = stubFetch();
    renderSection();
    await user.click(await screen.findByRole("button", { name: "Auswählen" }));
    await user.click(screen.getByRole("button", { name: /^1\. Mose 1:/ }));
    await user.click(
      screen.getByRole("switch", { name: "Verse mit offenem KI-Vorschlag neu taggen" }),
    );
    await waitFor(() => expect(estimates.length).toBeGreaterThan(0), { timeout: 3000 });
    expect(estimates.at(-1)).not.toHaveProperty("skipOpenProposals");
    expect(estimates.at(-1)).toMatchObject({ book: 1, fromChapter: 1, toChapter: 1 });
  });
});
