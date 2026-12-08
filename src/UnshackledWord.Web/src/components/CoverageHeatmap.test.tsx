import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { CoverageHeatmap, type HeatRow, heatKey } from "./CoverageHeatmap";

// Every cell is a Button with `data-pos`; counting Button renders per position tells which cells rendered.
const cellRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("./Button", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./Button")>();
  return {
    ...actual,
    Button: (props: Parameters<typeof actual.Button>[0]) => {
      const pos = (props as { "data-pos"?: string })["data-pos"];
      if (pos) cellRenders.set(pos, (cellRenders.get(pos) ?? 0) + 1);
      return actual.Button(props);
    },
  };
});

const rows: HeatRow[] = [
  {
    key: "1",
    label: "Genesis",
    cells: [1, 2, 3].map((c) => ({
      key: String(c),
      label: String(c),
      value: 0,
      total: 100,
      parts: { ai: c * 10, confirmed: c * 20 },
      title: `Genesis ${c}`,
    })),
  },
  {
    key: "8",
    label: "Ruth",
    cells: [1, 2].map((c) => ({
      key: String(c),
      label: String(c),
      value: 0,
      total: 100,
      parts: { ai: 0, confirmed: 0 },
      title: `Ruth ${c}`,
    })),
  },
];

/** The heatmap in selection mode with the selection held by the parent, as the LXX tagging tab does. */
function Selectable() {
  const [selection, setSelection] = useState<ReadonlySet<string>>(new Set());
  const toggle = (key: string) =>
    setSelection((prev) => {
      const next = new Set(prev);
      if (!next.delete(key)) next.add(key);
      return next;
    });
  const [onCell] = useState(
    () => (rowKey: string, cellKey: string) => toggle(heatKey(rowKey, cellKey)),
  );
  const [onRow] = useState(() => (rowKey: string) => {
    const row = rows.find((r) => r.key === rowKey);
    for (const cell of row?.cells ?? []) toggle(heatKey(rowKey, cell.key));
  });
  return (
    <CoverageHeatmap
      title="LXX"
      rows={rows}
      mode="tagging"
      legendParts={{ none: "ungetaggt", ai: "KI", confirmed: "bestätigt" }}
      selection={selection}
      onSelectCell={onCell}
      onSelectRow={onRow}
    />
  );
}

describe("CoverageHeatmap selection", () => {
  it("toggling one chapter re-renders only that cell (render count)", async () => {
    const user = userEvent.setup();
    render(<Selectable />);
    const cell = screen.getByRole("button", { name: "Genesis 2" });
    expect(cell).toHaveAttribute("aria-pressed", "false");
    // Focus moves the roving tab stop (two cells change); the snapshot is taken after it.
    act(() => cell.focus());
    const before = new Map(cellRenders);

    await user.click(cell);

    expect(cell).toHaveAttribute("aria-pressed", "true");
    expect(cellRenders.get("0-1")).toBeGreaterThan(before.get("0-1") ?? 0);
    for (const pos of ["0-0", "0-2", "1-0", "1-1"]) {
      expect(cellRenders.get(pos), pos).toBe(before.get(pos));
    }
  });

  it("a book toggle selects the whole row and shows a mixed state for a partial row", async () => {
    const user = userEvent.setup();
    render(<Selectable />);
    const ruth = screen.getByRole("button", { name: "Ruth" });
    expect(ruth).toHaveAttribute("aria-pressed", "false");

    await user.click(screen.getByRole("button", { name: "Ruth 1" }));
    expect(ruth).toHaveAttribute("aria-pressed", "mixed");

    await user.click(screen.getByRole("button", { name: "Genesis" }));
    expect(screen.getByRole("button", { name: "Genesis 3" })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
  });

  it("keyboard: arrows move the one tab stop, Enter toggles", async () => {
    const user = userEvent.setup();
    render(<Selectable />);
    const first = screen.getByRole("button", { name: "Genesis 1" });
    expect(first).toHaveAttribute("tabindex", "0");
    first.focus();
    await user.keyboard("{ArrowDown}");
    const ruth1 = screen.getByRole("button", { name: "Ruth 1" });
    expect(ruth1).toHaveFocus();
    expect(ruth1).toHaveAttribute("tabindex", "0");
    expect(first).toHaveAttribute("tabindex", "-1");
    await user.keyboard("{Enter}");
    expect(ruth1).toHaveAttribute("aria-pressed", "true");
  });

  it("tagging cells layer yellow and green by share and list every value for screen readers", () => {
    render(<Selectable />);
    const gen3 = screen.getByRole("button", { name: "Genesis 3" });
    // 30 % AI, 60 % confirmed: green 60 %, yellow covers about 3/4 of the rest
    expect(gen3.querySelector(".bg-tag-ok\\/60")).not.toBeNull();
    expect(gen3.querySelector(".bg-tag-ai\\/70")).not.toBeNull();
    expect(screen.getByRole("button", { name: "Ruth 1" }).querySelector("span")).toBeNull();
    expect(screen.getByRole("table")).toHaveTextContent("Ruth 2");
    expect(screen.getByText("bestätigt")).toBeInTheDocument();
  });
});
