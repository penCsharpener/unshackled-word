import { act, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { type BookWord, DEFAULT_BOOK_GEOMETRY, layoutBook } from "@/lib/bible/bookLayout";
import { measureFromTable } from "@/test/fixtures/bookMeasure";
import { BookView } from "./BookView";

const words: BookWord[] = Array.from({ length: 160 * 14 }, (_, i) => ({
  chapter: 1,
  verse: Math.floor(i / 14) + 1,
  text: `W${i}`,
}));
const pages = layoutBook({
  title: "Buch",
  words,
  geometry: DEFAULT_BOOK_GEOMETRY,
  measure: measureFromTable,
});
const rangeOf = () => "Bereich";

/** The size of the area; jsdom has no layout. */
let area = { width: 1340, height: 900 };
let resize: () => void = () => undefined;
const sizes = { clientWidth: () => area.width, clientHeight: () => area.height };

beforeEach(async () => {
  await i18n.changeLanguage("de");
  area = { width: 800, height: 900 };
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
});

/** The same pages laid out anew, as after a switch of the text. */
const otherPages = pages.map((page) => ({ ...page }));
let switchText: () => void = () => undefined;

const renderWord = vi.fn((_: number, text: string) => <span>{text}</span>);
const content = { renderWord, renderNumber: (_: number, verse: number) => verse };

function Book() {
  const [anchor, setAnchor] = useState<number | "end">(0);
  const [other, setOther] = useState(false);
  switchText = () => setOther((now) => !now);
  return (
    <BookView
      bookId={50}
      geometry={DEFAULT_BOOK_GEOMETRY}
      pages={other ? otherPages : pages}
      words={words}
      anchor={anchor}
      rangeOf={rangeOf}
      hasPreviousBook={false}
      hasNextBook={false}
      onMove={setAnchor}
      onLeave={() => undefined}
      content={content}
    />
  );
}

const region = () => screen.getByRole("region", { name: "Buchseite" });
const font = () => Number.parseFloat(region().style.getPropertyValue("--book-font-size"));
const percent = () => screen.getByRole("button", { name: /zurück auf 100/ }).textContent;
const key = (name: string, init = {}, target: Element | Window = window) =>
  fireEvent.keyDown(target, { key: name, ...init });
const position = () => screen.getByRole("navigation").querySelector("[aria-live]")?.textContent;
const touches = (distance: number) => ({
  touches: [
    { clientX: 200, clientY: 300 },
    { clientX: 200 + distance, clientY: 300 },
  ],
});

describe("BookView zoom", () => {
  it("multiplies the font by buttons, keys, Ctrl+wheel and pinch without rendering a word again", () => {
    const { container } = render(<Book />);
    const base = font();
    const lines = container.querySelectorAll(".book-line").length;
    renderWord.mockClear();

    fireEvent.click(screen.getByRole("button", { name: "Vergrößern" }));
    expect(percent()).toBe("125 %");
    expect(font()).toBeCloseTo(base * 1.25);
    expect(region().hasAttribute("data-zoom")).toBe(true);
    key("+", { shiftKey: true });
    key("+");
    expect(percent()).toBe("200 %");
    key("-");
    expect(percent()).toBe("150 %");
    fireEvent.wheel(region(), { ctrlKey: true, deltaY: -10 });
    expect(font()).toBeCloseTo(base * 1.5 * Math.exp(0.1));
    key("0");
    expect(font()).toBeCloseTo(base);
    expect(region().hasAttribute("data-zoom")).toBe(false);

    fireEvent.touchStart(region(), touches(100));
    fireEvent.touchMove(region(), touches(220));
    fireEvent.touchEnd(region(), { touches: [] });
    expect(percent()).toBe("220 %");
    fireEvent.click(screen.getByRole("button", { name: /zurück auf 100/ }));
    expect(percent()).toBe("100 %");

    expect(container.querySelectorAll(".book-line").length).toBe(lines);
    expect(renderWord).not.toHaveBeenCalled();
  });

  it("leaves modified keys and typing alone", () => {
    render(
      <>
        <input aria-label="Feld" />
        <Book />
      </>,
    );
    key("+", { ctrlKey: true });
    key("+", { metaKey: true });
    key("+", {}, screen.getByLabelText("Feld"));
    expect(percent()).toBe("100 %");
  });

  it("does not turn by wheel or swipe while zoomed, but by keys and buttons", () => {
    render(<Book />);
    const first = position();
    key("+");
    fireEvent.wheel(region(), { deltaY: 500 });
    fireEvent.wheel(region(), { deltaX: 500 });
    fireEvent.touchStart(region(), { touches: [{ clientX: 300, clientY: 400 }] });
    fireEvent.touchEnd(region(), { changedTouches: [{ clientX: 100, clientY: 400 }] });
    expect(position()).toBe(first);
    key("ArrowRight");
    expect(position()).not.toBe(first);
    expect(percent()).toBe("125 %");
    fireEvent.click(screen.getByRole("button", { name: "Zurückblättern" }));
    expect(percent()).toBe("125 %");
  });

  it("keeps the view where it is when the text of the zoomed page is switched", () => {
    render(<Book />);
    key("+");
    region().scrollTop = 700;
    act(() => switchText());
    expect(region().scrollTop).toBe(700);
    expect(percent()).toBe("125 %");
    // at 100 % the active word is brought into view as ever
    key("0");
    region().scrollTop = 700;
    act(() => switchText());
    expect(region().scrollTop).toBeLessThan(700);
  });

  it("goes back to 100 % when the stage changes, not on a resize within it", () => {
    render(<Book />);
    key("+");
    act(() => {
      area = { width: 780, height: 900 };
      resize();
    });
    expect(percent()).toBe("125 %");
    act(() => {
      area = { width: 390, height: 700 };
      resize();
    });
    expect(percent()).toBe("100 %");
    expect(region().hasAttribute("data-zoom")).toBe(false);
  });
});
