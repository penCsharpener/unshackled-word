import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { FormGlossRow } from "@/lib/formGlosses/api";
import { testQueryClient } from "@/test/agentFixtures";
import { FormGlossReviewSection } from "./FormGlossReviewSection";

// Counts the renders of every row (the memoized row is replaced by a memoized counting wrapper, so only real re-renders count).
const rowRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("./FormGlossReviewRow", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./FormGlossReviewRow")>();
  const { memo } = await import("react");
  return {
    ...actual,
    FormGlossReviewRow: memo(function Counted(
      props: Parameters<typeof actual.FormGlossReviewRow>[0],
    ) {
      const key = props.row.code;
      rowRenders.set(key, (rowRenders.get(key) ?? 0) + 1);
      return <actual.FormGlossReviewRow {...props} />;
    }),
  };
});

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

const row = (code: string, label: string, example: string, gloss: string): FormGlossRow => ({
  lemmaKey: "G3089 λύω",
  lemma: "λύω",
  code,
  suffix: "",
  label,
  example,
  gloss,
  status: "proposed",
  source: "ai",
  updatedAt: "2026-12-19T10:00:00Z",
});

const ROWS = [
  row("V-AAI-3S", "Verb Aorist Aktiv Indikativ 3. Person Singular", "ἔλυσεν", "er/sie/es löste"),
  row("V-PAI-1P", "Verb Präsens Aktiv Indikativ 1. Person Plural", "λύομεν", "wir lösen"),
  row("V-PAI-3S", "Verb Präsens Aktiv Indikativ 3. Person Singular", "λύει", "er/sie/es löst"),
  row("V-FAI-1S", "Verb Futur Aktiv Indikativ 1. Person Singular", "λύσω", "ich werde lösen"),
];

function stubFetch() {
  const calls: { method: string; url: string; body?: unknown }[] = [];
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input).replace(/^\/api/, "");
    const method = init?.method ?? "GET";
    const body = init?.body ? JSON.parse(String(init.body)) : undefined;
    calls.push({ method, url, body });
    if (method === "GET" && url.startsWith("/maintainer/grammar-forms/glosses?"))
      return json({
        page: 1,
        pageSize: 50,
        total: ROWS.length,
        proposed: ROWS.length,
        confirmed: 0,
        rejected: 0,
        rows: ROWS,
      });
    if (method === "PUT" && url === "/maintainer/grammar-forms/glosses") {
      const request = body as { action: string; gloss?: string };
      const base = ROWS.find((r) => r.code === (body as { code: string }).code);
      return json({
        gloss: request.action === "edit" ? request.gloss : base?.gloss,
        status: request.action === "reject" ? "rejected" : "confirmed",
        source: request.action === "edit" ? "human" : "ai",
        updatedAt: "2026-12-19T11:00:00Z",
      });
    }
    return new Response("", { status: 404 });
  });
  vi.stubGlobal("fetch", mock);
  return calls;
}

const puts = (calls: ReturnType<typeof stubFetch>) =>
  calls.filter((c) => c.method === "PUT").map((c) => c.body);

function renderSection() {
  return render(
    <QueryClientProvider client={testQueryClient()}>
      <FormGlossReviewSection />
    </QueryClientProvider>,
  );
}

const rowOf = (code: string) =>
  screen.getAllByTestId("form-gloss-row").find((el) => within(el).queryByText(code)) as HTMLElement;

beforeEach(async () => {
  await i18n.changeLanguage("de");
  rowRenders.clear();
});
afterEach(() => vi.unstubAllGlobals());

describe("FormGlossReviewSection (roadmap 0037.7f)", () => {
  it("lists the proposed glosses with label, form and status filter counts", async () => {
    const calls = stubFetch();
    renderSection();
    const first = (await screen.findAllByTestId("form-gloss-row"))[0] as HTMLElement;
    expect(first).toHaveTextContent("Verb Aorist Aktiv Indikativ 3. Person Singular");
    expect(first).toHaveTextContent("ἔλυσεν");
    expect(first).toHaveTextContent("er/sie/es löste");
    expect(screen.getByRole("option", { name: "Vorgeschlagen (4)" })).toBeInTheDocument();
    expect(calls[0]?.url).toBe("/maintainer/grammar-forms/glosses?status=proposed&page=1");
  });

  it("filters by lemma and status through the query", async () => {
    const calls = stubFetch();
    const user = userEvent.setup();
    renderSection();
    await screen.findAllByTestId("form-gloss-row");
    await user.type(screen.getByRole("searchbox", { name: "Lemma" }), "G3089");
    await waitFor(() =>
      expect(
        calls.some((c) => c.url.includes("lemma=G3089") && c.url.includes("status=proposed")),
      ).toBe(true),
    );
    await user.selectOptions(screen.getByLabelText("Status:"), "confirmed");
    await waitFor(() =>
      expect(
        calls.some((c) => c.url.includes("status=confirmed") && c.url.includes("page=1")),
      ).toBe(true),
    );
  });

  it("reviews by keyboard: j moves, c confirms and moves on, e edits and saves with Enter, r rejects", async () => {
    const calls = stubFetch();
    const user = userEvent.setup();
    renderSection();
    await screen.findAllByTestId("form-gloss-row");
    screen.getByRole("list", { name: "Glossen zur Prüfung" }).focus();
    expect(rowOf("V-AAI-3S")).toHaveAttribute("data-active");

    await user.keyboard("c");
    await waitFor(() =>
      expect(within(rowOf("V-AAI-3S")).getByText("Bestätigt")).toBeInTheDocument(),
    );
    expect(rowOf("V-PAI-1P")).toHaveAttribute("data-active");

    await user.keyboard("e");
    const input = within(rowOf("V-PAI-1P")).getByRole("textbox", { name: "Glosse bearbeiten" });
    await waitFor(() => expect(input).toHaveFocus());
    await user.clear(input);
    await user.type(input, "wir lösen auf{Enter}");
    await waitFor(() =>
      expect(within(rowOf("V-PAI-1P")).getByText("wir lösen auf")).toBeInTheDocument(),
    );
    expect(within(rowOf("V-PAI-1P")).getByText("Mensch")).toBeInTheDocument();

    await user.click(rowOf("V-PAI-3S"));
    screen.getByRole("list", { name: "Glossen zur Prüfung" }).focus();
    await user.keyboard("r");
    await waitFor(() =>
      expect(within(rowOf("V-PAI-3S")).getByText("Abgelehnt")).toBeInTheDocument(),
    );
    expect(rowOf("V-FAI-1S")).toHaveAttribute("data-active");

    await user.keyboard("{ArrowUp}{ArrowUp}k");
    expect(rowOf("V-AAI-3S")).toHaveAttribute("data-active");

    expect(puts(calls)).toEqual([
      { lemmaKey: "G3089 λύω", code: "V-AAI-3S", suffix: "", action: "confirm" },
      {
        lemmaKey: "G3089 λύω",
        code: "V-PAI-1P",
        suffix: "",
        action: "edit",
        gloss: "wir lösen auf",
      },
      { lemmaKey: "G3089 λύω", code: "V-PAI-3S", suffix: "", action: "reject" },
    ]);
    // the counts of the status filter follow the actions
    expect(screen.getByRole("option", { name: "Bestätigt (2)" })).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "Abgelehnt (1)" })).toBeInTheDocument();
  });

  it("an unchanged text on Enter confirms; Escape cancels the edit without a call", async () => {
    const calls = stubFetch();
    const user = userEvent.setup();
    renderSection();
    await screen.findAllByTestId("form-gloss-row");
    await user.click(within(rowOf("V-AAI-3S")).getByRole("button", { name: "Bearbeiten" }));
    await user.keyboard("{Escape}");
    expect(within(rowOf("V-AAI-3S")).queryByRole("textbox")).toBeNull();
    expect(puts(calls)).toEqual([]);

    await user.click(within(rowOf("V-AAI-3S")).getByRole("button", { name: "Bearbeiten" }));
    await user.keyboard("{Enter}");
    await waitFor(() =>
      expect(puts(calls)).toEqual([
        { lemmaKey: "G3089 λύω", code: "V-AAI-3S", suffix: "", action: "confirm" },
      ]),
    );
  });

  it("confirming one row re-renders only that row and the one that becomes active (render count)", async () => {
    stubFetch();
    const user = userEvent.setup();
    renderSection();
    await screen.findAllByTestId("form-gloss-row");
    screen.getByRole("list", { name: "Glossen zur Prüfung" }).focus();
    const before = new Map(rowRenders);
    await user.keyboard("c");
    await waitFor(() =>
      expect(within(rowOf("V-AAI-3S")).getByText("Bestätigt")).toBeInTheDocument(),
    );
    expect(rowRenders.get("V-AAI-3S")).toBeGreaterThan(before.get("V-AAI-3S") ?? 0);
    expect(rowRenders.get("V-PAI-3S")).toBe(before.get("V-PAI-3S"));
    expect(rowRenders.get("V-FAI-1S")).toBe(before.get("V-FAI-1S"));
  });
});
