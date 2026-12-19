import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { FormFillRow } from "@/lib/formFill/api";
import { testQueryClient } from "@/test/agentFixtures";
import { FormFillReviewSection } from "./FormFillReviewSection";

// Counts the renders of every row (the memoized row is replaced by a memoized counting wrapper, so only real re-renders count).
const rowRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("./FormFillReviewRow", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./FormFillReviewRow")>();
  const { memo } = await import("react");
  return {
    ...actual,
    FormFillReviewRow: memo(function Counted(
      props: Parameters<typeof actual.FormFillReviewRow>[0],
    ) {
      const key = props.row.addition.code;
      rowRenders.set(key, (rowRenders.get(key) ?? 0) + 1);
      return <actual.FormFillReviewRow {...props} />;
    }),
  };
});

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

const NEIGHBOURS = [
  { code: "V-PAI-1S", label: "Verb Präsens Aktiv Indikativ 1. Person Singular", form: "λύω" },
  { code: "V-PAI-3S", label: "Verb Präsens Aktiv Indikativ 3. Person Singular", form: "λύει" },
];

let nextId = 1;
const row = (code: string, label: string, form: string, attested = 0): FormFillRow => ({
  addition: {
    id: nextId++,
    lemmaKey: "G3089 λύω",
    strongs: "G3089",
    code,
    form,
    formKey: form,
    source: "KI-Lauf",
    status: "proposed",
    origin: "ai",
    updatedAt: "2026-12-19T10:00:00Z",
  },
  lemma: "λύω",
  label,
  attested,
  table: "finite.indicative.active",
  neighbours: NEIGHBOURS,
});

let ROWS: FormFillRow[] = [];

function stubFetch() {
  const calls: { method: string; url: string; body?: unknown }[] = [];
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input).replace(/^\/api/, "");
    const method = init?.method ?? "GET";
    const body = init?.body ? JSON.parse(String(init.body)) : undefined;
    calls.push({ method, url, body });
    if (method === "GET" && url.startsWith("/maintainer/grammar-forms/additions/review?"))
      return json({
        page: 1,
        pageSize: 50,
        total: ROWS.length,
        proposed: ROWS.length,
        confirmed: 0,
        rejected: 0,
        rows: ROWS,
      });
    if (method === "PUT" && url === "/maintainer/grammar-forms/additions/review") {
      const request = body as { id: number; action: string; form?: string };
      const base = ROWS.find((r) => r.addition.id === request.id) as FormFillRow;
      return json({
        addition: {
          ...base.addition,
          form: request.action === "edit" ? request.form : base.addition.form,
          status: request.action === "reject" ? "rejected" : "confirmed",
          origin: request.action === "edit" ? "human" : "ai",
        },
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
      <FormFillReviewSection />
    </QueryClientProvider>,
  );
}

const idOf = (code: string) => ROWS.find((r) => r.addition.code === code)?.addition.id as number;
const rowById = (code: string) => document.getElementById(`form-fill-${idOf(code)}`) as HTMLElement;

beforeEach(async () => {
  await i18n.changeLanguage("de");
  rowRenders.clear();
  nextId = 1;
  ROWS = [
    row("V-AAI-3S", "Verb Aorist Aktiv Indikativ 3. Person Singular", "ἔλυσεν"),
    row("V-PAI-1P", "Verb Präsens Aktiv Indikativ 1. Person Plural", "λύομεν"),
    row("V-PAI-2P", "Verb Präsens Aktiv Indikativ 2. Person Plural", "λύετε"),
    row("V-FAI-1S", "Verb Futur Aktiv Indikativ 1. Person Singular", "λύσω", 4),
  ];
});
afterEach(() => vi.unstubAllGlobals());

describe("FormFillReviewSection (roadmap 0037.11f)", () => {
  it("lists the proposals with label, form, table and the attested neighbours", async () => {
    const calls = stubFetch();
    renderSection();
    await screen.findAllByTestId("form-fill-row");
    const first = rowById("V-AAI-3S");
    expect(first).toHaveTextContent("Verb Aorist Aktiv Indikativ 3. Person Singular");
    expect(first).toHaveTextContent("ἔλυσεν");
    expect(first).toHaveTextContent("finite.indicative.active");
    expect(within(first).getByTestId("form-fill-neighbours")).toHaveTextContent("λύω · V-PAI-1S");
    expect(within(first).getByTestId("form-fill-neighbours")).toHaveTextContent("λύει · V-PAI-3S");
    expect(screen.getByRole("option", { name: "Vorgeschlagen (4)" })).toBeInTheDocument();
    expect(calls[0]?.url).toBe("/maintainer/grammar-forms/additions/review?status=proposed&page=1");
  });

  it("filters by lemma, table and status through the query", async () => {
    const calls = stubFetch();
    const user = userEvent.setup();
    renderSection();
    await screen.findAllByTestId("form-fill-row");
    await user.type(screen.getByRole("searchbox", { name: "Lemma" }), "G3089");
    await waitFor(() => expect(calls.some((c) => c.url.includes("lemma=G3089"))).toBe(true));
    await user.type(screen.getByRole("textbox", { name: "Tabelle" }), "participle.*");
    await waitFor(() =>
      expect(
        calls.some(
          (c) =>
            c.url.includes("tableFilter=participle.*") || c.url.includes("tableFilter=participle."),
        ),
      ).toBe(true),
    );
    await user.selectOptions(screen.getByLabelText("Status:"), "confirmed");
    await waitFor(() => expect(calls.some((c) => c.url.includes("status=confirmed"))).toBe(true));
  });

  it("an attested proposal can only be rejected", async () => {
    stubFetch();
    renderSection();
    await screen.findAllByTestId("form-fill-row");
    const attested = rowById("V-FAI-1S");
    expect(within(attested).getByRole("button", { name: "Bestätigen" })).toBeDisabled();
    expect(within(attested).getByRole("button", { name: "Bearbeiten" })).toBeDisabled();
    expect(within(attested).getByRole("button", { name: "Ablehnen" })).toBeEnabled();
    expect(attested).toHaveTextContent("Inzwischen belegt (4×)");
  });

  it("reviews by keyboard: c confirms and moves on, e edits and saves with Enter, r rejects", async () => {
    const calls = stubFetch();
    const user = userEvent.setup();
    renderSection();
    await screen.findAllByTestId("form-fill-row");
    screen.getByRole("list", { name: "Formen zur Prüfung" }).focus();
    expect(rowById("V-AAI-3S")).toHaveAttribute("data-active");

    await user.keyboard("c");
    await waitFor(() =>
      expect(within(rowById("V-AAI-3S")).getByText("Bestätigt")).toBeInTheDocument(),
    );
    expect(rowById("V-PAI-1P")).toHaveAttribute("data-active");

    await user.keyboard("e");
    const input = within(rowById("V-PAI-1P")).getByRole("textbox", { name: "Form bearbeiten" });
    await waitFor(() => expect(input).toHaveFocus());
    await user.clear(input);
    await user.type(input, "λύομεν{Enter}");
    await waitFor(() => expect(puts(calls)).toHaveLength(2));

    await user.click(rowById("V-PAI-2P"));
    screen.getByRole("list", { name: "Formen zur Prüfung" }).focus();
    await user.keyboard("r");
    await waitFor(() =>
      expect(within(rowById("V-PAI-2P")).getByText("Abgelehnt")).toBeInTheDocument(),
    );

    expect(puts(calls)).toEqual([
      { id: idOf("V-AAI-3S"), action: "confirm" },
      { id: idOf("V-PAI-1P"), action: "confirm" },
      { id: idOf("V-PAI-2P"), action: "reject" },
    ]);
    expect(screen.getByRole("option", { name: "Bestätigt (2)" })).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "Abgelehnt (1)" })).toBeInTheDocument();
  });

  it("a corrected form is sent as edit; Escape cancels without a call", async () => {
    const calls = stubFetch();
    const user = userEvent.setup();
    renderSection();
    await screen.findAllByTestId("form-fill-row");
    await user.click(within(rowById("V-AAI-3S")).getByRole("button", { name: "Bearbeiten" }));
    await user.keyboard("{Escape}");
    expect(within(rowById("V-AAI-3S")).queryByRole("textbox")).toBeNull();
    expect(puts(calls)).toEqual([]);

    await user.click(within(rowById("V-AAI-3S")).getByRole("button", { name: "Bearbeiten" }));
    const input = within(rowById("V-AAI-3S")).getByRole("textbox", { name: "Form bearbeiten" });
    await user.clear(input);
    await user.type(input, "ἔλυσε{Enter}");
    await waitFor(() =>
      expect(puts(calls)).toEqual([{ id: idOf("V-AAI-3S"), action: "edit", form: "ἔλυσε" }]),
    );
    await waitFor(() =>
      expect(within(rowById("V-AAI-3S")).getByText("Mensch")).toBeInTheDocument(),
    );
  });

  it("confirming one row re-renders only that row and the one that becomes active (render count)", async () => {
    stubFetch();
    const user = userEvent.setup();
    renderSection();
    await screen.findAllByTestId("form-fill-row");
    screen.getByRole("list", { name: "Formen zur Prüfung" }).focus();
    const before = new Map(rowRenders);
    await user.keyboard("c");
    await waitFor(() =>
      expect(within(rowById("V-AAI-3S")).getByText("Bestätigt")).toBeInTheDocument(),
    );
    expect(rowRenders.get("V-AAI-3S")).toBeGreaterThan(before.get("V-AAI-3S") ?? 0);
    expect(rowRenders.get("V-PAI-2P")).toBe(before.get("V-PAI-2P"));
    expect(rowRenders.get("V-FAI-1S")).toBe(before.get("V-FAI-1S"));
  });
});
