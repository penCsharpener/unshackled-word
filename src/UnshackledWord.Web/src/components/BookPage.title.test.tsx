import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import "@/i18n";
import { type BookLine, type BookPageLayout, DEFAULT_BOOK_GEOMETRY } from "@/lib/bible/bookLayout";
import { BookPage } from "./BookPage";

const text = (word: number): BookLine => ({
  kind: "text",
  height: 1,
  verses: [],
  indent: 0,
  wordSpacing: 0,
  items: [{ word, text: `w${word}` }],
});
const page: BookPageLayout = {
  number: 1,
  columns: [
    {
      lines: [{ kind: "title", text: "1. Mose", height: 4, wide: true }, text(0)],
      start: 0,
      end: 1,
    },
    { lines: [{ kind: "space", height: 4 }, text(1)], start: 1, end: 2 },
  ],
};
const numbers = (shown: BookPageLayout) => {
  const { container } = render(
    <BookPage
      page={shown}
      geometry={{ ...DEFAULT_BOOK_GEOMETRY, linesPerColumn: 7 }}
      range=""
      ruler
    />,
  );
  return [...container.querySelectorAll(".book-ruler > span")].map((line) => line.textContent);
};

describe("BookPage with a title", () => {
  it("numbers the lines from the fifth one on, below the title", () => {
    expect(numbers(page)).toEqual(["", "", "", "", "5", "6", "7"]);
    expect(document.querySelector(".book-title")).toHaveAttribute("data-wide");
  });

  it("numbers every line without a title", () => {
    const second = page.columns[1] as BookPageLayout["columns"][number];
    const plain = { ...page, columns: [{ ...second, lines: [text(1)] }] };
    expect(numbers(plain)).toEqual(["1", "2", "3", "4", "5", "6", "7"]);
  });
});
