import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { VerseGrid } from "./VerseGrid";

/** Rendered `Button`s by accessible name: shows which cells render. */
const renders = vi.hoisted(() => ({ labels: [] as string[] }));
vi.mock("@/components/Button", async (original) => {
  const actual = await original<typeof import("@/components/Button")>();
  return {
    ...actual,
    Button: (props: Parameters<typeof actual.Button>[0]) => {
      if (props["aria-label"]) renders.labels.push(props["aria-label"]);
      return actual.Button(props);
    },
  };
});

const verses = [1, 2, 3, 4, 5, 6];

function setup(disabled = false) {
  const save = vi.fn(async (change: { verses: number[] }) => ({
    passId: 7,
    changed: change.verses,
  }));
  const store = new ChapterReadingStore({ save, onError: vi.fn() });
  store.setVerses(verses);
  store.load({ passId: 7, verses: [1] }, store.editStamp());
  render(
    <VerseGrid store={store} verses={verses} label="Verse von Johannes 3" disabled={disabled} />,
  );
  return { store, save };
}

const cell = (verse: number) => screen.getByRole("button", { name: `Vers ${verse} gelesen` });
const pressed = () => verses.filter((v) => cell(v).getAttribute("aria-pressed") === "true");

beforeEach(async () => {
  renders.labels.length = 0;
  await i18n.changeLanguage("de");
});
afterEach(() => Reflect.deleteProperty(document, "elementFromPoint"));

describe("VerseGrid", () => {
  it("is a named group of toggles with the saved state", () => {
    setup();
    expect(screen.getByRole("group", { name: "Verse von Johannes 3" })).toBeInTheDocument();
    expect(pressed()).toEqual([1]);
  });

  it("re-renders only the ticked verse", async () => {
    setup();
    renders.labels.length = 0;
    await userEvent.click(cell(3));
    expect(pressed()).toEqual([1, 3]);
    expect(renders.labels).toEqual(["Vers 3 gelesen"]);
  });

  it("marks a dragged range with one request and re-renders only the verses that change", async () => {
    const { save } = setup();
    renders.labels.length = 0;
    fireEvent.pointerDown(cell(2), { button: 0, pointerId: 1 });
    document.elementFromPoint = () => cell(4);
    fireEvent.pointerMove(cell(2), { pointerId: 1, clientY: 300 });
    fireEvent.pointerUp(cell(2), { pointerId: 1 });
    expect(pressed()).toEqual([1, 2, 3, 4]);
    await waitFor(() => expect(save).toHaveBeenCalledTimes(1));
    expect(new Set(renders.labels)).toEqual(
      new Set(["Vers 2 gelesen", "Vers 3 gelesen", "Vers 4 gelesen"]),
    );
  });

  it("has one tab stop and moves with the arrow keys without changing the chapter", async () => {
    setup();
    const tabbable = () => verses.filter((v) => cell(v).tabIndex === 0);
    expect(tabbable()).toEqual([1]);
    cell(1).focus();
    await userEvent.keyboard("{ArrowRight}{ArrowRight}");
    expect(cell(3)).toHaveFocus();
    expect(tabbable()).toEqual([3]);
    await userEvent.keyboard("{End}");
    expect(cell(6)).toHaveFocus();
    await userEvent.keyboard("{Home}");
    expect(cell(1)).toHaveFocus();
    const event = new KeyboardEvent("keydown", {
      key: "ArrowLeft",
      bubbles: true,
      cancelable: true,
    });
    cell(1).dispatchEvent(event);
    expect(event.defaultPrevented).toBe(true);
  });

  it("toggles with Space", async () => {
    setup();
    cell(2).focus();
    await userEvent.keyboard(" ");
    expect(pressed()).toEqual([1, 2]);
    await userEvent.keyboard(" ");
    expect(pressed()).toEqual([1]);
  });

  it("cannot be changed while disabled", async () => {
    const { save } = setup(true);
    expect(cell(2)).toBeDisabled();
    await userEvent.click(cell(2));
    expect(save).not.toHaveBeenCalled();
    expect(pressed()).toEqual([1]);
  });
});
