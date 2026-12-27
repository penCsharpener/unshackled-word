import { act, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { type BookWord, DEFAULT_BOOK_GEOMETRY, layoutBook } from "@/lib/bible/bookLayout";
import { positionOfWord } from "@/lib/bible/bookStage";
import { measureFromTable } from "@/test/fixtures/bookMeasure";
import { BookView } from "./BookView";

const words: BookWord[] = [1, 2].flatMap((chapter) =>
  Array.from({ length: 40 * 14 }, (_, i) => ({
    chapter,
    verse: Math.floor(i / 14) + 1,
    text: `W${chapter}-${i}`,
  })),
);
const pages = layoutBook({
  title: "Buch",
  words,
  geometry: DEFAULT_BOOK_GEOMETRY,
  measure: measureFromTable,
});
const rangeOf = () => "Bereich";

/** The size of the area; jsdom has no layout. */
let area = { width: 1340, height: 900, content: 0 };
let resize: () => void = () => undefined;

const sizes = {
  clientWidth: () => area.width,
  clientHeight: () => area.height,
  scrollHeight: () => area.content || area.height,
};

beforeEach(async () => {
  await i18n.changeLanguage("de");
  area = { width: 1340, height: 900, content: 0 };
  for (const [name, get] of Object.entries(sizes)) {
    Object.defineProperty(HTMLElement.prototype, name, { configurable: true, get });
  }
  vi.stubGlobal(
    "ResizeObserver",
    class {
      constructor(callback: () => void) {
        resize = callback;
      }
      observe() {}
      disconnect() {}
    },
  );
});

afterEach(() => {
  for (const name of Object.keys(sizes)) Reflect.deleteProperty(HTMLElement.prototype, name);
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

const left = vi.fn();
const moved = vi.fn();

function Book({ start = 0, hasNext = false }: { start?: number | "end"; hasNext?: boolean }) {
  const [anchor, setAnchor] = useState(start);
  return (
    <BookView
      bookId={50}
      geometry={DEFAULT_BOOK_GEOMETRY}
      pages={pages}
      words={words}
      anchor={anchor}
      rangeOf={rangeOf}
      hasPreviousBook={false}
      hasNextBook={hasNext}
      onMove={(word) => {
        moved(word);
        setAnchor(word);
      }}
      onLeave={left}
    />
  );
}

const size = (width: number, height: number, content = 0) =>
  act(() => {
    area = { width, height, content };
    resize();
  });
const region = () => screen.getByRole("region", { name: "Buchseite" });
const label = () => screen.getByRole("navigation").querySelector("[aria-live]")?.textContent;
const key = (name: string, target: Element | Window = window) =>
  fireEvent.keyDown(target, { key: name });
const swipe = (dx: number, dy = 0) => {
  fireEvent.touchStart(region(), { touches: [{ clientX: 300, clientY: 400 }] });
  fireEvent.touchEnd(region(), { changedTouches: [{ clientX: 300 + dx, clientY: 400 + dy }] });
};

describe("BookView", () => {
  it("names the part in every stage and keeps the active word over stage changes", () => {
    moved.mockClear();
    // a word on the right page, in its right column
    const word = (pages[1]?.columns[1]?.start ?? 0) + 3;
    const { container } = render(<Book start={word} />);
    expect(positionOfWord(pages, word)).toEqual({ page: 1, column: 1 });
    const lines = () => [...container.querySelectorAll(".book-line")].map((l) => l.textContent);
    const all = lines();
    expect(label()).toBe("Seiten 1–2");
    size(800, 900);
    expect(label()).toBe("Seite 2, rechts");
    size(390, 700);
    expect(label()).toBe("Seite 2, rechts, Spalte 2");
    size(2620, 1942);
    expect(label()).toBe("Seiten 1–2");
    expect(lines()).toEqual(all);
    expect(moved).not.toHaveBeenCalled();
  });

  it("goes through the four columns by swipe, then on to the next pages", () => {
    area = { width: 390, height: 700, content: 0 };
    render(<Book />);
    const seen = [label()];
    for (let i = 0; i < 4; i++) {
      swipe(-120, 10);
      seen.push(label());
    }
    expect(seen).toEqual([
      "Seite 1, links, Spalte 1",
      "Seite 1, links, Spalte 2",
      "Seite 2, rechts, Spalte 1",
      "Seite 2, rechts, Spalte 2",
      "Seite 3, links, Spalte 1",
    ]);
    swipe(120);
    expect(label()).toBe("Seite 2, rechts, Spalte 2");
    swipe(20); // too short
    expect(label()).toBe("Seite 2, rechts, Spalte 2");
  });

  it("turns by keys, but not while typing or with a dialog open", () => {
    render(
      <>
        <input aria-label="Feld" />
        <Book />
      </>,
    );
    key("ArrowRight", screen.getByLabelText("Feld"));
    expect(label()).toBe("Seiten 1–2");
    const dialog = document.body.appendChild(document.createElement("div"));
    dialog.setAttribute("role", "dialog");
    key("PageDown");
    expect(label()).toBe("Seiten 1–2");
    dialog.remove();
    key("PageDown");
    expect(label()).toMatch(/^Seiten? 3/);
    key("ArrowLeft");
    expect(label()).toBe("Seiten 1–2");
  });

  it("scrolls a page that is too high first, turns at its end and lands at the bottom going back", () => {
    area = { width: 800, height: 500, content: 1200 };
    render(<Book />);
    const element = region();
    key("PageDown");
    expect(element.scrollTop).toBe(450);
    expect(label()).toBe("Seite 1, links");
    swipe(0, -100); // not yet at the end when the finger came down
    expect(label()).toBe("Seite 1, links");
    key("ArrowRight"); // scrolls to the end
    expect(label()).toBe("Seite 1, links");
    key("ArrowRight");
    expect(label()).toBe("Seite 2, rechts");
    expect(element.scrollTop).toBe(0);
    swipe(0, 100); // at the top: back
    expect(label()).toBe("Seite 1, links");
    expect(element.scrollTop).toBe(1200);
  });

  it("turns once per wheel gesture and lets a high page scroll", () => {
    vi.useFakeTimers({ now: 10_000 });
    render(<Book />);
    const wheel = (init: WheelEventInit) => fireEvent.wheel(region(), init);
    wheel({ deltaY: 100 });
    wheel({ deltaY: 100 });
    expect(label()).toMatch(/^Seiten? 3/);
    act(() => vi.advanceTimersByTime(400));
    wheel({ deltaX: -100 });
    expect(label()).toBe("Seiten 1–2");
    size(800, 500, 900);
    act(() => vi.advanceTimersByTime(400));
    // the event is not cancelled: the browser scrolls
    expect(wheel({ deltaY: 100 })).toBe(true);
    expect(label()).toBe("Seite 1, links");
  });

  it("keeps the focus in the book when the page with the focused element is turned away", () => {
    const { container } = render(<Book />);
    // stands for a word of the page
    const word = container.querySelector(".book-line") as HTMLElement;
    word.tabIndex = 0;
    word.focus();
    key("PageDown");
    expect(region()).toHaveFocus();
  });

  it("ends at the book, and hands over to the next one", () => {
    left.mockClear();
    const { unmount } = render(<Book start={words.length - 1} />);
    expect(screen.getByRole("button", { name: "Weiterblättern" })).toBeDisabled();
    key("ArrowRight");
    expect(left).not.toHaveBeenCalled();
    unmount();
    render(<Book start={words.length - 1} hasNext />);
    key("ArrowRight");
    expect(left).toHaveBeenCalledWith(1);
  });

  it("renders only the two pages of the open book and shows an empty right page at an odd end", () => {
    area = { width: 800, height: 900, content: 0 };
    const { container } = render(<Book start={words.length - 1} />);
    expect(container.querySelectorAll(".book-page")).toHaveLength(2);
    expect(screen.getAllByRole("region", { name: /^Seite \d+:/ })).toHaveLength(1);
    expect(container.querySelectorAll(".book-page:empty")).toHaveLength(1);
  });
});
