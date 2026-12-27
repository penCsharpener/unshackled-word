import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { type BookWord, DEFAULT_BOOK_GEOMETRY, layoutBook } from "@/lib/bible/bookLayout";
import { layoutOriginal } from "@/lib/bible/originalPages";
import type { OriginalText } from "@/lib/bible/types";
import { BookView } from "./BookView";
import { Button } from "./Button";

const geometry = DEFAULT_BOOK_GEOMETRY;
const measure = (text: string) => text.length * 0.5;
const words: BookWord[] = Array.from({ length: 160 * 14 }, (_, i) => ({
  chapter: 1,
  verse: Math.floor(i / 14) + 1,
  text: `W${i}`,
  book: 19,
  hebRefId: 19_001_001 + Math.floor(i / 14),
  position: (i % 14) + 1,
}));
const text: OriginalText = {
  bibleBookId: 19,
  text: "original",
  language: "hebrew",
  verses: Array.from({ length: 160 }, (_, v) => ({
    hebRefId: 19_001_001 + v,
    ids: [],
    words: [`א${v + 1}`, "בבב", "גגג", "דדד"],
  })),
};
const pages = layoutOriginal({
  pages: layoutBook({ title: "Buch", words, geometry, measure }),
  words,
  texts: new Map([[19, text]]),
  geometry,
  measureOf: () => measure,
  titles: new Map([[0, "Buch"]]),
});

const sizes = { clientWidth: () => 1340, clientHeight: () => 900 };
beforeEach(async () => {
  await i18n.changeLanguage("de");
  for (const [name, get] of Object.entries(sizes)) {
    Object.defineProperty(HTMLElement.prototype, name, { configurable: true, get });
  }
});
afterEach(() => {
  for (const name of Object.keys(sizes)) Reflect.deleteProperty(HTMLElement.prototype, name);
});

const renderWord = vi.fn((_: number, word: string) => <span>{word}</span>);
const renderMargin = vi.fn(() => null);
const renderNumber = vi.fn((index: number, verse: number) => <i data-index={index}>{verse}</i>);
const content = { renderWord, renderNumber, renderMargin };
const rangeOf = () => "Bereich";

function Book() {
  const [anchor, setAnchor] = useState<number | "end">(0);
  return (
    <>
      <Button onClick={() => setAnchor(3 * 14)}>Vers 4</Button>
      <BookView
        bookId={19}
        geometry={geometry}
        pages={pages}
        words={words}
        anchor={anchor}
        rangeOf={rangeOf}
        hasPreviousBook={false}
        hasNextBook={false}
        onMove={setAnchor}
        onLeave={() => undefined}
        content={content}
      />
    </>
  );
}

describe("BookView with the original text", () => {
  it("prints plain words from right to left and numbers that know their German verse", () => {
    const { container } = render(<Book />);
    expect(renderWord).not.toHaveBeenCalled();
    expect(renderMargin).not.toHaveBeenCalled();
    expect(container.querySelector(".book-column")).toHaveAttribute("dir", "rtl");
    expect(container.querySelector(".book-title")).toHaveAttribute("dir", "ltr");
    for (const number of container.querySelectorAll<HTMLElement>(".book-verses i")) {
      expect(words[Number(number.dataset.index)]?.verse).toBe(Number(number.textContent));
    }
  });

  it("renders no page again when another verse of it becomes active or the zoom changes", () => {
    render(<Book />);
    renderNumber.mockClear();
    fireEvent.click(screen.getByRole("button", { name: "Vers 4" }));
    fireEvent.keyDown(window, { key: "+" });
    expect(renderNumber).not.toHaveBeenCalled();
    fireEvent.keyDown(window, { key: "ArrowRight" });
    expect(renderNumber).toHaveBeenCalled();
  });
});
