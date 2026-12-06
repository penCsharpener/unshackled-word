import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { CompositionEntry } from "@/lib/composition/reviewApi";
import { fixtureStructure } from "@/test/fixtures/bibleStructure";
import { entryConfirmed, entryWithProposal } from "@/test/fixtures/composition";
import { fixtureComposedOf, fixtureSummary } from "@/test/fixtures/strongsStats";
import { StrongsStatsHeader } from "./StrongsStatsHeader";

// "Gebildet aus" for maintainers (roadmap 0034.13f): proposal panel, inline editor, signed-out view.

interface Stub {
  role?: string;
  entry?: () => CompositionEntry | Response;
  put?: (body: unknown) => Response;
  confirm?: (body: unknown) => Response;
}

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

function stubFetch({ role, entry, put, confirm }: Stub) {
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const method = init?.method ?? "GET";
    const body = typeof init?.body === "string" ? JSON.parse(init.body) : undefined;
    if (url.includes("/auth/me")) {
      return role
        ? json({ userId: 1, email: "m@example.org", displayName: "M", roles: [role] })
        : new Response("", { status: 401 });
    }
    if (url.includes("/meta-bible/structure")) return json(fixtureStructure);
    if (url.includes("/strongsSummary/")) {
      return json({
        ...fixtureSummary,
        strongs: "G1922",
        compositionState: "links",
        composedOf: fixtureComposedOf,
      });
    }
    if (url.includes("/maintainer/composition/entries/")) {
      if (method === "PUT") return put?.(body) ?? json(entryConfirmed);
      const answer = entry?.() ?? entryWithProposal;
      return answer instanceof Response ? answer : json(answer);
    }
    if (url.includes("/maintainer/composition/proposals/confirm")) {
      return confirm?.(body) ?? json({ done: ["G1922"], skipped: [], entries: [] });
    }
    return new Response("", { status: 404 });
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

function renderHeader() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <AuthProvider>
        <MemoryRouter>
          <StrongsStatsHeader strongs="G1922" onSelectBook={vi.fn()} onSelectRendering={vi.fn()} />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

const compositionCalls = (fetchMock: ReturnType<typeof stubFetch>) =>
  fetchMock.mock.calls
    .map(([url, init]) => `${init?.method ?? "GET"} ${String(url)}`)
    .filter((call) => call.includes("/maintainer/composition/"));

beforeEach(async () => {
  await i18n.changeLanguage("de");
});
afterEach(() => vi.unstubAllGlobals());

describe("StrongsStatsHeader composition editing", () => {
  it("shows signed-out readers only the confirmed parts: no edit button, no proposal", async () => {
    const fetchMock = stubFetch({});
    renderHeader();
    expect(await screen.findByTestId("composed-of")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Wortbildung bearbeiten" })).toBeNull();
    expect(screen.queryByTestId("composition-proposal")).toBeNull();
    expect(compositionCalls(fetchMock)).toEqual([]);
  });

  it("shows a reader role no edit button and no proposal", async () => {
    const fetchMock = stubFetch({ role: "Reviewer" });
    renderHeader();
    expect(await screen.findByTestId("composed-of")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Wortbildung bearbeiten" })).toBeNull();
    expect(compositionCalls(fetchMock)).toEqual([]);
  });

  it("shows a maintainer the open proposal and confirms it", async () => {
    const user = userEvent.setup();
    let confirmed = false;
    const fetchMock = stubFetch({
      role: "Maintainer",
      entry: () => (confirmed ? entryConfirmed : entryWithProposal),
      confirm: (body) => {
        expect(body).toEqual({ keys: ["G1922"] });
        confirmed = true;
        return json({ done: ["G1922"], skipped: [], entries: [] });
      },
    });
    renderHeader();
    const panel = await screen.findByTestId("composition-proposal");
    expect(within(panel).getByText("Vorschlag")).toBeInTheDocument();
    expect(within(panel).getByText("KI")).toBeInTheDocument();
    expect(within(panel).getByText("Sicherheit hoch")).toBeInTheDocument();
    expect(within(panel).getByText("Lauf #12")).toBeInTheDocument();
    expect(within(panel).getByText(/Noch nicht öffentlich/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Wortbildung bearbeiten" })).toBeInTheDocument();

    await user.click(within(panel).getByRole("button", { name: "Übernehmen" }));
    await waitFor(() => expect(screen.queryByTestId("composition-proposal")).toBeNull());
    expect(compositionCalls(fetchMock)).toContain(
      "POST /api/maintainer/composition/proposals/confirm",
    );
  });

  it("opens the editor from the proposal and shows the server's cycle message", async () => {
    const user = userEvent.setup();
    stubFetch({
      role: "Maintainer",
      put: () =>
        json(
          {
            statusCode: 400,
            message: "One or more errors occurred!",
            errors: {
              generalErrors: [
                "Cycle: G1922 -> G1108 -> G1922. A component chain must never lead back to the word itself.",
              ],
            },
          },
          400,
        ),
    });
    renderHeader();
    const panel = await screen.findByTestId("composition-proposal");
    await user.click(within(panel).getByRole("button", { name: "Bearbeiten" }));
    const editor = screen.getByRole("form", { name: "Wortbildung bearbeiten" });
    expect(within(editor).getAllByTestId("composition-part-row")).toHaveLength(2);
    expect(screen.queryByTestId("composition-proposal")).toBeNull();

    await user.click(within(editor).getByRole("button", { name: "Als manuelle Angabe speichern" }));
    expect(await within(editor).findByRole("alert")).toHaveTextContent(
      "Cycle: G1922 -> G1108 -> G1922.",
    );
  });

  it("saves a manual set from the pencil button and closes the editor", async () => {
    const user = userEvent.setup();
    let saved: unknown;
    stubFetch({
      role: "Admin",
      entry: () => entryConfirmed,
      put: (body) => {
        saved = body;
        return json(entryConfirmed);
      },
    });
    renderHeader();
    await user.click(await screen.findByRole("button", { name: "Wortbildung bearbeiten" }));
    const editor = screen.getByRole("form", { name: "Wortbildung bearbeiten" });
    expect(within(editor).getByLabelText("Ergebnis:")).toHaveValue("primitive");
    await user.selectOptions(within(editor).getByLabelText("Ergebnis:"), "foreign");
    await user.click(within(editor).getByRole("button", { name: "Als manuelle Angabe speichern" }));
    await waitFor(() => expect(screen.queryByRole("form")).toBeNull());
    expect(saved).toEqual({ outcome: "foreign", parts: [] });
  });
});
