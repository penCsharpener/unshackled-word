import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { READER_LAYOUTS, type ReaderColumnsState } from "@/lib/bible/readerLayout";
import css from "@/styles/index.css?raw";
import { ReaderColumns } from "./ReaderColumns";
import { WordFlyout, type WordFlyoutProps } from "./WordFlyout";

const COLUMNS: ReaderColumnsState[] = ["single", "none", "left", "right", "both"];
const PLACEMENTS: WordFlyoutProps["placement"][] = ["over-left", "over-right", "margin-right"];
const combinations = COLUMNS.flatMap((columns) => PLACEMENTS.map((p) => [columns, p] as const));

function columnsWith(columns: ReaderColumnsState, placement?: WordFlyoutProps["placement"]) {
  return (
    <ReaderColumns
      columns={columns}
      title={<h1>Kapitel</h1>}
      left={
        columns === "left" || columns === "both"
          ? {
              tools: ["original", "tsk"],
              active: "original",
              onChange: () => {},
              children: <p>Ausgabe</p>,
            }
          : undefined
      }
      right={
        columns === "right" || columns === "both"
          ? {
              tools: ["tsk", "similar"],
              active: "tsk",
              onChange: () => {},
              children: <p>Schalter</p>,
              pane: <p>Verweise des Verses</p>,
            }
          : undefined
      }
      overlay={
        placement && (
          <WordFlyout
            id="detail"
            label="Wort"
            title="Vers 1"
            placement={placement}
            recent={[]}
            onRecent={() => {}}
            onClose={() => {}}
            contentKey="a"
          >
            Inhalt
          </WordFlyout>
        )
      }
    >
      <article className="reader-text">Text</article>
    </ReaderColumns>
  );
}

beforeEach(() => i18n.changeLanguage("de"));
afterEach(cleanup);

describe("ReaderColumns", () => {
  it.each(combinations)(
    "columns %s, fly-out %s: laid over the grid, not part of it",
    (columns, placement) => {
      const { container, rerender } = render(columnsWith(columns));
      const grid = container.querySelector("[data-columns]") as HTMLElement;
      const text = container.querySelector(".reader-body") as HTMLElement;
      const before = text.outerHTML;
      rerender(columnsWith(columns, placement));
      expect(grid).toHaveAttribute("data-columns", columns);
      const flyout = container.querySelector("[data-flyout]") as HTMLElement;
      expect(flyout).toHaveAttribute("data-flyout", placement);
      // the rules in index.css expect it directly in the grid, beside head and body
      expect(flyout.parentElement).toBe(grid);
      expect(text.outerHTML).toBe(before);
    },
  );

  it("has a rule for every placement and every set of columns", () => {
    for (const p of PLACEMENTS) expect(css).toContain(`data-flyout="${p}"`);
    for (const c of COLUMNS.filter((c) => c !== "none"))
      expect(css).toContain(`data-columns="${c}"`);
  });

  it("puts head and pane of each side under its own name, the pane outside the text", () => {
    const { container } = render(columnsWith("both"));
    const left = screen.getByRole("complementary", { name: "Randspalte" });
    const right = screen.getByRole("complementary", { name: "Rechte Randspalte" });
    expect(within(left).getByRole("tab", { name: "Grundtext" })).toBeInTheDocument();
    expect(within(right).getByRole("tab", { name: "Ähnlich" })).toBeInTheDocument();
    expect(container.querySelector('.reader-pane[data-side="left"]')).toBeNull();
    const pane = container.querySelector('.reader-body > .reader-pane[data-side="right"]');
    expect(pane).toHaveTextContent("Verweise des Verses");
    expect(pane?.closest(".reader-text")).toBeNull();
  });

  it("puts heading and side heads in row 1 of the grid, the strip as a sticky grid item", () => {
    const { container, rerender } = render(columnsWith("both"));
    const grid = container.querySelector(".reader-columns") as HTMLElement;
    const title = container.querySelector(".reader-title") as HTMLElement;
    expect(title.parentElement).toBe(grid);
    expect(title).toContainElement(screen.getByRole("heading", { name: "Kapitel" }));
    for (const side of container.querySelectorAll(".reader-head-side")) {
      expect(side.parentElement).toBe(grid);
    }
    // no strip unless something is shown in it
    expect(container.querySelector(".reader-strip")).toBeNull();
    rerender(
      <ReaderColumns columns="single" title="T" strip={<p>Markiert: Liebe</p>}>
        <article className="reader-text">Text</article>
      </ReaderColumns>,
    );
    expect(container.querySelector(".reader-columns > .reader-strip")).toHaveTextContent(
      "Markiert: Liebe",
    );
  });

  it("makes the side heads and the strip sticky over the whole chapter", () => {
    expect(css).toMatch(/\.reader-head-side \{[^}]*position: sticky[^}]*grid-row: 1 \/ -1/);
    expect(css).toMatch(/\.reader-strip \{[^}]*position: sticky/);
  });

  it("gives every side head the same minimum height, so the text does not move on a tab change", () => {
    expect(css).toMatch(/\.reader-head-side \{[^}]*min-height: calc\(var\(--spacing\) \* 28\)/);
  });

  it("uses the widths of the layout table in the tokens", () => {
    const widths = READER_LAYOUTS.filter((l) => l.left.length > 0).map((l) => l.minWidth);
    expect(widths).toEqual([
      /--breakpoint-reader-two: (.+);/.exec(css)?.[1],
      /--breakpoint-reader-three: (.+);/.exec(css)?.[1],
    ]);
  });

  it("switches the tool with the tabs, also with the arrow keys", async () => {
    const onChange = vi.fn();
    render(
      <ReaderColumns
        columns="left"
        title={null}
        left={{
          tools: ["original", "lxx", "tsk"],
          active: "original",
          onChange,
          children: "Ausgabe",
        }}
      >
        Text
      </ReaderColumns>,
    );
    const tabs = within(screen.getByRole("tablist", { name: "Inhalt der Randspalte" }));
    expect(tabs.getAllByRole("tab").map((tab) => tab.textContent)).toEqual([
      "Grundtext",
      "LXX",
      "Verweise",
    ]);
    expect(tabs.getByRole("tab", { name: "Grundtext" })).toHaveAttribute("aria-selected", "true");
    await userEvent.click(tabs.getByRole("tab", { name: "Verweise" }));
    expect(onChange).toHaveBeenLastCalledWith("tsk");
    tabs.getByRole("tab", { name: "Grundtext" }).focus();
    await userEvent.keyboard("{ArrowRight}");
    expect(onChange).toHaveBeenLastCalledWith("lxx");
  });
});
