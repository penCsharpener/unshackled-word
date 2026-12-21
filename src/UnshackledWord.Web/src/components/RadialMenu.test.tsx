import { act, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useRef, useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { HOLD_MS, useHold } from "@/lib/useHold";
import { Button } from "./Button";
import { RadialMenu, type RadialMenuHandle, type RadialMenuItem } from "./RadialMenu";

const onTap = vi.fn();
const onSelect = vi.fn();
const onActiveChange = vi.fn();

const items: RadialMenuItem[] = ["Oben", "Rechts", "Unten", "Links"].map((name) => ({
  key: name,
  label: name,
  description: `Aktion ${name}`,
  icon: "M4 4h16",
  disabled: name === "Unten",
  onSelect: () => onSelect(name),
}));

function Host() {
  const button = useRef<HTMLButtonElement>(null);
  const ring = useRef<RadialMenuHandle>(null);
  const [open, setOpen] = useState<{ keyboard: boolean }>();
  const { handlers } = useHold({
    onTap,
    onHold: (keyboard) => setOpen({ keyboard }),
    onSlide: (point) => ring.current?.slide(point),
    onRelease: () => ring.current?.release(),
    onCancel: () => ring.current?.cancel(),
  });
  return (
    <>
      <Button ref={button} {...handlers}>
        Knopf
      </Button>
      {open && (
        <RadialMenu
          ref={ring}
          label="Ring"
          items={items}
          anchor={button}
          centre={{ value: "1 / 2", text: "Mitte" }}
          closeLabel="Schließen"
          autoFocusItem={open.keyboard}
          onActiveChange={(item) => onActiveChange(item?.key)}
          onClose={() => setOpen(undefined)}
        />
      )}
    </>
  );
}

const button = () => screen.getByRole("button", { name: "Knopf" });
const menu = () => screen.queryByRole("menu", { name: "Ring" });
const item = (name: string) => screen.getByRole("menuitem", { name: `Aktion ${name}` });

// jsdom: 1024 x 768 and the button at 0,0, so the ring is pushed to the centre 142,142
const CENTRE = 142;
const RIGHT = { clientX: CENTRE + 100, clientY: CENTRE };
const BELOW = { clientX: CENTRE, clientY: CENTRE + 100 };

const down = () =>
  fireEvent.pointerDown(button(), { button: 0, pointerId: 1, clientX: 0, clientY: 0 });
const move = (point: { clientX: number; clientY: number }) =>
  fireEvent.pointerMove(button(), { pointerId: 1, ...point });
const up = () => {
  fireEvent.pointerUp(button(), { pointerId: 1 });
  // the browser sends this click after every mouse gesture
  fireEvent.click(button(), { detail: 1 });
};
const wait = (ms: number) => act(() => vi.advanceTimersByTime(ms));

beforeEach(() => vi.clearAllMocks());

describe("RadialMenu with pointer", () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it("taps before the hold time, opens after it without a tap", () => {
    render(<Host />);
    down();
    wait(HOLD_MS - 1);
    up();
    expect(onTap).toHaveBeenCalledTimes(1);
    wait(1000);
    expect(menu()).toBeNull();

    down();
    wait(HOLD_MS);
    expect(menu()).toBeInTheDocument();
    up();
    expect(onTap).toHaveBeenCalledTimes(1);
    expect(menu()).toBeInTheDocument();
    fireEvent.click(item("Links"));
    expect(onSelect).toHaveBeenCalledWith("Links");
    expect(menu()).toBeNull();
  });

  it("runs the item under the finger on release", () => {
    render(<Host />);
    down();
    wait(HOLD_MS);
    move({ clientX: 5, clientY: 5 });
    expect(onActiveChange).not.toHaveBeenCalled();
    move(RIGHT);
    expect(onActiveChange).toHaveBeenLastCalledWith("Rechts");
    expect(screen.getByText("Aktion Rechts")).toBeInTheDocument();
    up();
    expect(onSelect.mock.calls).toEqual([["Rechts"]]);
    expect(onActiveChange).toHaveBeenLastCalledWith(undefined);
    expect(onTap).not.toHaveBeenCalled();
    expect(menu()).toBeNull();
  });

  it("stays open when released in the centre or on a disabled item", () => {
    render(<Host />);
    down();
    wait(HOLD_MS);
    move(BELOW);
    expect(screen.getByText("Aktion Unten")).toBeInTheDocument();
    up();
    expect(menu()).toBeInTheDocument();
    fireEvent.click(item("Unten"));
    expect(onSelect).not.toHaveBeenCalled();
    fireEvent.click(screen.getByTestId("radial-menu-scrim"));
    expect(menu()).toBeNull();
    expect(button()).toHaveFocus();
  });

  it("cancels: moving away before the hold, and a pointer the browser takes", () => {
    render(<Host />);
    down();
    move({ clientX: 40, clientY: 0 });
    wait(HOLD_MS);
    up();
    expect(menu()).toBeNull();
    expect(onTap).not.toHaveBeenCalled();

    down();
    wait(HOLD_MS);
    move(RIGHT);
    fireEvent.pointerCancel(button(), { pointerId: 1 });
    expect(onActiveChange).toHaveBeenLastCalledWith(undefined);
    expect(onSelect).not.toHaveBeenCalled();
    expect(menu()).toBeInTheDocument();
  });

  it("opens by right click and never shows the context menu of the browser", () => {
    render(<Host />);
    down();
    // a long touch: the event is prevented (false), the timer opens the ring
    expect(fireEvent.contextMenu(button())).toBe(false);
    expect(menu()).toBeNull();
    up();
    expect(fireEvent.contextMenu(button(), { button: 2 })).toBe(false);
    expect(menu()).toHaveFocus();
    expect(fireEvent.contextMenu(item("Oben"))).toBe(false);
    fireEvent.pointerMove(item("Oben"), RIGHT);
    expect(onActiveChange).toHaveBeenLastCalledWith("Rechts");
  });
});

describe("RadialMenu with keyboard", () => {
  it("moves with arrows, Home and End, skips nothing and wraps around", async () => {
    render(<Host />);
    button().focus();
    await userEvent.keyboard("{ArrowUp}");
    expect(item("Oben")).toHaveFocus();
    await userEvent.keyboard("{ArrowLeft}");
    expect(item("Links")).toHaveFocus();
    await userEvent.keyboard("{ArrowRight}{ArrowDown}{ArrowDown}");
    expect(item("Unten")).toHaveFocus();
    await userEvent.keyboard("{Enter}");
    expect(menu()).toBeInTheDocument();
    await userEvent.keyboard("{Home}");
    expect(item("Oben")).toHaveFocus();
    await userEvent.keyboard("{End} ");
    expect(onSelect.mock.calls).toEqual([["Links"]]);
    expect(button()).toHaveFocus();
    expect(onTap).not.toHaveBeenCalled();
  });

  it("closes with Escape and Tab and returns the focus", async () => {
    render(<Host />);
    button().focus();
    for (const key of ["{Escape}", "{Tab}"]) {
      await userEvent.keyboard(`{ArrowUp}${key}`);
      expect(menu()).toBeNull();
      expect(button()).toHaveFocus();
    }
    expect(onSelect).not.toHaveBeenCalled();
  });

  it("keeps its keys from the page, browser shortcuts excepted", () => {
    render(<Host />);
    expect(fireEvent.keyDown(button(), { key: "ArrowUp" })).toBe(false);
    for (const key of ["ArrowLeft", "ArrowRight", "Enter", "Escape", "n"]) {
      if (!menu()) fireEvent.keyDown(button(), { key: "ArrowUp" });
      expect(fireEvent.keyDown(item("Oben"), { key }), key).toBe(false);
    }
    expect(fireEvent.keyDown(item("Oben"), { key: "r", ctrlKey: true })).toBe(true);
    expect(fireEvent.keyDown(item("Oben"), { key: "F5" })).toBe(true);
  });
});
