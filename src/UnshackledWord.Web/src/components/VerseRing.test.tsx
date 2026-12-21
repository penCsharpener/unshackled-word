import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useRef } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { ringSegment, VERSE_RING } from "@/lib/radial";
import { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { Button } from "./Button";
import { VerseRing, type VerseRingProps } from "./VerseRing";

/** Segments drawn, by index: shows which of them render. */
const drawn = vi.hoisted(() => ({ indexes: [] as number[] }));
vi.mock("@/lib/radial", async (original) => {
  const actual = await original<typeof import("@/lib/radial")>();
  return {
    ...actual,
    ringSegment: (...args: Parameters<typeof actual.ringSegment>) => {
      drawn.indexes.push(args[0]);
      return actual.ringSegment(...args);
    },
  };
});

const numbers = (from: number, to: number) =>
  Array.from({ length: to - from + 1 }, (_, i) => from + i);
const onClose = vi.fn();
/** Keys that reach the page below without being handled. */
const pageKeys = vi.fn();
const listen = (event: KeyboardEvent) => {
  if (!event.defaultPrevented) pageKeys(event.key);
};

function Host(props: Pick<VerseRingProps, "store" | "verses" | "autoFocusVerse">) {
  const button = useRef<HTMLButtonElement>(null);
  return (
    <>
      <Button ref={button}>Knopf</Button>
      <VerseRing {...props} anchor={button} onClose={onClose} />
    </>
  );
}

function setup(verses: number[], read: number[] = [], autoFocusVerse = false) {
  const save = vi.fn(async (change: { verses: number[]; read: boolean }) => ({
    passId: 7,
    changed: change.verses,
  }));
  const store = new ChapterReadingStore({ save, onError: vi.fn() });
  store.setVerses(verses);
  store.load({ passId: 7, verses: read }, store.editStamp());
  const view = render(<Host store={store} verses={verses} autoFocusVerse={autoFocusVerse} />);
  return { store, save, ...view };
}

const segments = () => screen.getAllByRole("checkbox");
const shown = () => segments().map((s) => Number(s.getAttribute("data-ring-verse")));
const segment = (verse: number) => screen.getByRole("checkbox", { name: `Vers ${verse} gelesen` });
const ticked = () =>
  segments()
    .filter((s) => s.getAttribute("aria-checked") === "true")
    .map((s) => Number(s.getAttribute("data-ring-verse")));
const hub = () => screen.getByRole("button", { name: "Schließen" });
const next = () => screen.getByRole("button", { name: "Nächste Verse" });
const back = () => screen.getByRole("button", { name: "Vorherige Verse" });
const scrim = () => screen.getByTestId("verse-ring-scrim");

/** The ring sits at the top left corner of the window here: the button of jsdom is at 0, 0. */
const MIDDLE = VERSE_RING.size + 10;
const at = (verse: number) => {
  const all = shown();
  const { centre } = ringSegment(all.indexOf(verse), all.length, VERSE_RING);
  return {
    clientX: MIDDLE + centre.x - VERSE_RING.size,
    clientY: MIDDLE + centre.y - VERSE_RING.size,
  };
};
const down = (verse: number, pointerId = 1) =>
  fireEvent.pointerDown(segment(verse), { button: 0, pointerId, ...at(verse) });
const move = (verse: number, pointerId = 1) =>
  fireEvent.pointerMove(scrim(), { pointerId, ...at(verse) });
const up = (pointerId = 1) => fireEvent.pointerUp(scrim(), { pointerId });
/** Moves verse by verse, as a finger does. */
const through = (...verses: number[]) => {
  for (const verse of verses) move(verse);
};

beforeEach(async () => {
  await i18n.changeLanguage("de");
  window.addEventListener("keydown", listen);
});
afterEach(() => {
  window.removeEventListener("keydown", listen);
  vi.clearAllMocks();
});

describe("VerseRing pages", () => {
  it.each([
    [36, [36]],
    [40, [40]],
    [41, [40, 1]],
    [176, [40, 40, 40, 40, 16]],
  ])("splits %i verses into pages of 40", async (total, sizes) => {
    setup(numbers(1, total));
    let first = 1;
    for (const [index, size] of sizes.entries()) {
      if (index > 0) await userEvent.click(next());
      expect(shown()).toEqual(numbers(first, first + size - 1));
      first += size;
    }
    if (sizes.length === 1) {
      expect(screen.queryByRole("button", { name: "Nächste Verse" })).toBeNull();
    } else {
      expect(next()).toHaveAttribute("aria-disabled", "true");
      await userEvent.click(next());
      expect(shown()).toHaveLength(sizes.at(-1) as number);
      await userEvent.click(back());
      expect(shown()).toHaveLength(40);
    }
  });

  it("uses the verse numbers of the reader in Psalm 143", async () => {
    const { save } = setup(numbers(2, 13));
    expect(shown()).toEqual(numbers(2, 13));
    expect(hub()).toHaveTextContent("0 / 12");
    down(2);
    through(3, 4);
    up();
    await waitFor(() => expect(save.mock.calls.map(([c]) => c.verses)).toEqual([[2, 3, 4]]));
  });

  it("opens on the page of the resume point and marks verse 100 of Psalm 119 on the third", async () => {
    const { save } = setup(numbers(1, 176), numbers(1, 85));
    expect(shown()).toEqual(numbers(81, 120));
    down(100);
    up();
    await waitFor(() =>
      expect(save).toHaveBeenCalledExactlyOnceWith({ verses: [100], read: true }, 7),
    );
    expect(ticked()).toContain(100);
  });

  it("opens on the first page once the chapter is read", () => {
    setup(numbers(1, 50), numbers(1, 50));
    expect(shown()).toEqual(numbers(1, 40));
  });

  it("keeps the focus in the ring when the page of the focused verse goes", async () => {
    setup(numbers(1, 80));
    down(3);
    up();
    expect(segment(3)).toHaveFocus();
    fireEvent.click(next());
    expect(screen.getByRole("dialog")).toHaveFocus();
  });
});

describe("VerseRing pointer", () => {
  it("marks John 3:6-12 with one drag and one request", async () => {
    const { save } = setup(numbers(1, 36));
    expect(hub()).toHaveTextContent("0 / 36");
    down(6);
    through(7, 8, 9, 10, 11, 12);
    expect(hub()).toHaveTextContent("V. 6–12");
    expect(hub()).toHaveTextContent("gelesen");
    expect(ticked()).toEqual(numbers(6, 12));
    expect(save).not.toHaveBeenCalled();
    up();
    await waitFor(() =>
      expect(save).toHaveBeenCalledExactlyOnceWith({ verses: numbers(6, 12), read: true }, 7),
    );
    expect(hub()).toHaveTextContent("7 / 36");
  });

  it("lets the first verse decide: a drag from a read verse unmarks", async () => {
    const { save } = setup(numbers(1, 36), [4, 5, 7]);
    down(7);
    through(6, 5, 4);
    expect(hub()).toHaveTextContent("ungelesen");
    up();
    expect(ticked()).toEqual([]);
    await waitFor(() =>
      expect(save).toHaveBeenCalledExactlyOnceWith({ verses: [4, 5, 7], read: false }, 7),
    );
  });

  it("toggles one verse by tap", () => {
    setup(numbers(1, 36), [3]);
    down(3);
    up();
    down(4);
    up();
    expect(ticked()).toEqual([4]);
  });

  it("ends a drag at the top instead of jumping to the other end", () => {
    const { store } = setup(numbers(1, 36));
    down(3);
    through(2, 1, 36, 35);
    expect(ticked()).toEqual([1, 2, 3]);
    // and it follows again on the way back
    through(36, 1, 2);
    expect(ticked()).toEqual([2, 3]);
    up();
    act(() => store.mark([2, 3], false));
    down(35);
    through(36, 1, 2, 3);
    expect(ticked()).toEqual([35, 36]);
    up();
    expect(ticked()).toEqual([35, 36]);
  });

  it("goes the long way round when the pointer does, and across the centre", () => {
    setup(numbers(1, 36));
    down(1);
    through(10, 20, 30, 36);
    expect(ticked()).toEqual(numbers(1, 36));
    fireEvent.pointerCancel(scrim(), { pointerId: 1 });
    down(6);
    fireEvent.pointerMove(scrim(), { pointerId: 1, clientX: MIDDLE, clientY: MIDDLE });
    expect(ticked()).toEqual([6]);
    move(24);
    expect(ticked()).toEqual(numbers(6, 24));
  });

  it("restores the verses when the browser takes the pointer away or the ring goes", () => {
    const { save, store, unmount } = setup(numbers(1, 36), [2]);
    down(5);
    through(6, 7);
    // a second finger changes nothing
    move(20, 2);
    up(2);
    expect(ticked()).toEqual([2, 5, 6, 7]);
    fireEvent.pointerCancel(scrim(), { pointerId: 1 });
    expect(ticked()).toEqual([2]);
    down(5);
    unmount();
    expect(store.isRead(5)).toBe(false);
    expect(save).not.toHaveBeenCalled();
  });

  it("shows the verse under the pointer and closes by scrim and centre", () => {
    setup(numbers(1, 36), [8]);
    move(8);
    expect(hub()).toHaveTextContent("V. 8gelesen");
    move(9);
    expect(hub()).toHaveTextContent("V. 9ungelesen");
    fireEvent.pointerMove(scrim(), { clientX: MIDDLE, clientY: MIDDLE });
    expect(hub()).toHaveTextContent("1 / 36");
    fireEvent.click(scrim());
    fireEvent.click(hub());
    expect(onClose).toHaveBeenCalledTimes(2);
    expect(screen.getByRole("button", { name: "Knopf" })).toHaveFocus();
  });

  it("re-renders only the segment of a tick", () => {
    const { store } = setup(numbers(1, 36));
    drawn.indexes.length = 0;
    act(() => store.mark([5], true));
    expect(drawn.indexes).toEqual([4]);
    act(() => store.undo(store.lastChange() as NonNullable<ReturnType<typeof store.lastChange>>));
    expect(drawn.indexes).toEqual([4, 4]);
    expect(ticked()).toEqual([]);
  });
});

describe("VerseRing keyboard", () => {
  it("moves with the arrow keys across pages and toggles, without reaching the page", async () => {
    setup(numbers(1, 41), numbers(1, 39), true);
    expect(segment(40)).toHaveFocus();
    await userEvent.keyboard(" ");
    expect(ticked()).toEqual(numbers(1, 40));
    await userEvent.keyboard("{ArrowRight}");
    expect(shown()).toEqual([41]);
    expect(segment(41)).toHaveFocus();
    await userEvent.keyboard("{Enter}");
    expect(ticked()).toEqual([41]);
    await userEvent.keyboard("{ArrowRight}");
    expect(segment(1)).toHaveFocus();
    await userEvent.keyboard("{PageDown}");
    expect(segment(41)).toHaveFocus();
    await userEvent.keyboard("{PageUp}{End}{Home}{ArrowLeft}gn{Escape}");
    expect(onClose).toHaveBeenCalledOnce();
    expect(pageKeys).not.toHaveBeenCalled();
  });

  it("starts at the resume point after opening by pointer", async () => {
    setup(numbers(1, 36), [1, 2]);
    expect(screen.getByRole("dialog")).toHaveFocus();
    await userEvent.keyboard("{ArrowRight}");
    expect(segment(3)).toHaveFocus();
  });

  it("goes round verses and centre buttons with Tab; the buttons work by keyboard", async () => {
    setup(numbers(1, 80), [1, 2], true);
    await userEvent.keyboard("{Tab}");
    expect(hub()).toHaveFocus();
    await userEvent.keyboard("{Tab}{Tab}");
    expect(next()).toHaveFocus();
    await userEvent.keyboard("{Enter}");
    expect(shown()).toEqual(numbers(41, 80));
    expect(next()).toHaveFocus();
    await userEvent.keyboard("{Tab}");
    expect(segment(41)).toHaveFocus();
    await userEvent.keyboard("{Shift>}{Tab}{/Shift}");
    expect(next()).toHaveFocus();
    await userEvent.keyboard("{Shift>}{Tab}{/Shift} ");
    expect(shown()).toEqual(numbers(1, 40));
  });
});
