import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { testQueryClient } from "@/test/agentFixtures";
import { CompositionRunReport } from "./CompositionRunReport";

// Every row shows one StatusBadge with its kind; counting its renders per text tells which row rendered.
const badgeRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/StatusBadge", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/StatusBadge")>();
  return {
    ...actual,
    StatusBadge: (props: Parameters<typeof actual.StatusBadge>[0] & { children?: ReactNode }) => {
      const text = String(props.children);
      badgeRenders.set(text, (badgeRenders.get(text) ?? 0) + 1);
      return actual.StatusBadge(props);
    },
  };
});

const report = {
  runId: 11,
  rejected: 1,
  flagged: 2,
  items: [
    { key: "G0094", lemma: "ἄδικος", kind: "rejected", reason: "Unknown key.", answer: "links" },
    { key: "H1254A", lemma: "בָּרָא", kind: "flagged", reason: "Low confidence." },
    { key: "H7965", lemma: "שָׁלוֹם", kind: "flagged", reason: "Hedged." },
  ],
};

function renderReport() {
  vi.stubGlobal(
    "fetch",
    vi.fn(async () => new Response(JSON.stringify(report), { status: 200 })),
  );
  render(
    <QueryClientProvider client={testQueryClient()}>
      <MemoryRouter>
        <CompositionRunReport runId={11} status="completed" />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const keys = () =>
  screen
    .queryAllByTestId("composition-report-row")
    .map((tr) => within(tr).getAllByRole("link")[0]?.textContent);

beforeEach(async () => {
  await i18n.changeLanguage("de");
  badgeRenders.clear();
});
afterEach(() => vi.unstubAllGlobals());

describe("CompositionRunReport", () => {
  it("is a collapsible section, open at first, with a scrolling table under a sticky header", async () => {
    const user = userEvent.setup();
    renderReport();
    const summary = await screen.findByText("Bericht: 1 abgelehnt, 2 markiert");
    const details = screen.getByTestId("composition-run-report");
    expect(details).toHaveAttribute("open");
    expect(screen.getAllByTestId("composition-report-row")).toHaveLength(3);
    const table = screen.getByRole("table");
    expect(table.parentElement?.className).toContain("max-h-96");
    expect(table.parentElement?.className).toContain("overflow-auto");
    expect(table.querySelector("thead")?.className).toContain("sticky");

    await user.click(summary);
    expect(details).not.toHaveAttribute("open");
  });

  it("filters by Greek or Hebrew typed without accents or points and by Strong's key; kept rows do not re-render", async () => {
    const user = userEvent.setup();
    renderReport();
    await screen.findAllByTestId("composition-report-row");
    const field = screen.getByLabelText("Eintrag filtern");

    await user.type(field, "αδικ");
    await waitFor(() => expect(keys()).toEqual(["ἄδικος G0094"]));
    expect(screen.getByText("1 von 3")).toBeInTheDocument();

    await user.clear(field);
    await waitFor(() => expect(keys()).toHaveLength(3));
    const before = new Map(badgeRenders);
    await user.type(field, "שלום");
    await waitFor(() => expect(keys()).toEqual(["שָׁלוֹם H7965"]));
    // the flagged H7965 row stayed through every keystroke: its badge never rendered again
    expect(badgeRenders.get("Markiert")).toBe(before.get("Markiert"));

    await user.clear(field);
    await user.type(field, "h1254");
    await waitFor(() => expect(keys()).toEqual(["בָּרָא H1254A"]));

    await user.clear(field);
    await user.type(field, "G9999");
    expect(await screen.findByText("Kein Eintrag passt zum Filter.")).toBeInTheDocument();
  });
});
