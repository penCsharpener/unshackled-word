import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { type DayBar, DayBars } from "./DayBars";

/** Every render of a day with a value creates one `<rect>` element. */
const created = vi.hoisted(() => ({ bars: 0 }));
vi.mock("react/jsx-dev-runtime", async (importOriginal) => {
  const actual = await importOriginal<{ jsxDEV: (...args: unknown[]) => unknown }>();
  return {
    ...actual,
    jsxDEV: (...args: unknown[]) => {
      if (args[0] === "rect") created.bars += 1;
      return actual.jsxDEV(...args);
    },
  };
});

const days = (values: number[]): DayBar[] =>
  values.map((value, i) => ({ key: `d${i}`, value, tip: `Tag ${i + 1}: ${value} Verse` }));

const row = () => screen.getByRole("slider", { name: "Verse je Tag" });
const heights = () =>
  [...row().querySelectorAll("[data-day]")].map(
    (bar) => bar.querySelector("rect")?.getAttribute("height") ?? null,
  );
const bar = (index: number) => row().querySelector(`[data-day="${index}"]`) as HTMLElement;

const show = (values: number[]) =>
  render(<DayBars label="Verse je Tag" days={days(values)} tone="read" />);

describe("DayBars", () => {
  it("scales the bars to the highest day, keeps small ones visible and draws none for zero", () => {
    show([0, 1, 50, 100]);
    expect(heights()).toEqual([null, "4%", "50%", "100%"]);
  });

  it("draws nothing for days that are all zero, and nothing at all without days", () => {
    const { rerender } = show([0, 0]);
    expect(heights()).toEqual([null, null]);
    rerender(<DayBars label="Verse je Tag" days={[]} tone="read" />);
    expect(screen.queryByRole("slider")).toBeNull();
  });

  it("is one tab stop that starts at the last day and moves with the keys, within its ends", async () => {
    const user = userEvent.setup();
    show([1, 2, 3, 4]);
    expect(screen.queryByText("Tag 4: 4 Verse")).toBeNull();
    await user.tab();
    expect(row()).toHaveFocus();
    expect(row()).toHaveAttribute("aria-valuetext", "Tag 4: 4 Verse");
    expect(screen.getByText("Tag 4: 4 Verse")).toBeInTheDocument();

    const steps: [string, number][] = [
      ["{ArrowRight}", 4],
      ["{ArrowLeft}", 3],
      ["{Home}", 1],
      ["{ArrowLeft}", 1],
      ["{ArrowRight}", 2],
      ["{End}", 4],
    ];
    for (const [key, day] of steps) {
      await user.keyboard(key);
      expect(row()).toHaveAttribute("aria-valuenow", String(day));
      expect(screen.getByText(`Tag ${day}: ${day} Verse`)).toBeInTheDocument();
    }

    await user.keyboard("{Escape}");
    expect(screen.queryByText("Tag 4: 4 Verse")).toBeNull();
    await user.keyboard("{ArrowLeft}");
    expect(screen.getByText("Tag 3: 3 Verse")).toBeInTheDocument();
    await user.tab();
    expect(document.body).toHaveFocus();
    expect(screen.queryByText("Tag 3: 3 Verse")).toBeNull();
  });

  it("leaves other keys and shortcuts to the page", () => {
    show([1, 2]);
    expect(fireEvent.keyDown(row(), { key: "ArrowLeft", altKey: true })).toBe(true);
    expect(fireEvent.keyDown(row(), { key: "f" })).toBe(true);
    expect(fireEvent.keyDown(row(), { key: "ArrowLeft" })).toBe(false);
  });

  it("shows the tip of the day under the pointer, and of the tapped day until the focus leaves", async () => {
    const user = userEvent.setup();
    show([1, 2, 3]);
    await user.hover(bar(0));
    expect(screen.getByText("Tag 1: 1 Verse")).toBeInTheDocument();
    await user.unhover(row());
    expect(screen.queryByText("Tag 1: 1 Verse")).toBeNull();

    await user.pointer({ keys: "[TouchA]", target: bar(1) });
    fireEvent.pointerLeave(row());
    expect(row()).toHaveAttribute("aria-valuenow", "2");
    expect(screen.getByText("Tag 2: 2 Verse")).toBeInTheDocument();
    await user.tab();
    expect(screen.queryByText("Tag 2: 2 Verse")).toBeNull();
  });

  it("renders only the day left and the day entered when moving on", async () => {
    const user = userEvent.setup();
    show([1, 2, 3, 4]);
    await user.tab();
    created.bars = 0;
    await user.keyboard("{ArrowLeft}");
    expect(row()).toHaveAttribute("aria-valuenow", "3");
    expect(created.bars).toBe(2);
  });
});
