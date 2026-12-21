import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { BibleStructureBook } from "@/lib/bible/types";
import { BookChapterPicker, type BookChapterPickerProps } from "./BookChapterPicker";

const NAMES: Record<number, [string, string, number]> = {
  1: ["1. Mose", "Genesis", 50],
  19: ["Psalmen", "Psalms", 150],
  39: ["Maleachi", "Malachi", 4],
  40: ["Matthäus", "Matthew", 28],
  50: ["Philipper", "Philippians", 4],
  53: ["2. Thessalonicher", "2 Thessalonians", 3],
  57: ["Philemon", "Philemon", 1],
  66: ["Offenbarung", "Revelation", 22],
};

/** All 66 books: ids 1–39 Old, 40–66 New Testament. */
const books: BibleStructureBook[] = Array.from({ length: 66 }, (_, index) => {
  const id = index + 1;
  const [nameDe, nameEn, chapters] = NAMES[id] ?? [`Buch ${id}`, `Book ${id}`, 5];
  return {
    id,
    testament: id <= 39 ? "ot" : "nt",
    nameDe,
    nameEn,
    abbreviationDe: nameDe,
    abbreviationEn: nameEn,
    versesPerChapter: Array<number>(chapters).fill(10),
  };
});

function setup(props: Partial<BookChapterPickerProps> = {}) {
  return render(
    <MemoryRouter>
      <BookChapterPicker books={books} currentBookId={50} currentChapter={4} {...props} />
    </MemoryRouter>,
  );
}

const trigger = () => screen.getByRole("button", { name: /Philipper 4/ });
const dialog = () => screen.getByRole("dialog");
const area = (name: string) => within(dialog()).getByRole("region", { name });
const bookButtons = (name: string) =>
  within(area(name)).getAllByRole("button") as HTMLButtonElement[];
const book = (name: string) =>
  within(dialog())
    .getAllByRole("button", { name })
    .find((b) => b.hasAttribute("data-slot")) as HTMLElement;
const chapterLinks = () => within(dialog()).queryAllByRole("link") as HTMLAnchorElement[];

let pageRenders = 0;
function Page() {
  pageRenders++;
  return <BookChapterPicker books={books} currentBookId={50} currentChapter={4} />;
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
});
afterEach(() => vi.restoreAllMocks());

describe("BookChapterPicker", () => {
  it("shows the current reference and opens the popover on a click", async () => {
    setup();
    expect(trigger()).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    await userEvent.click(trigger());
    expect(trigger()).toHaveAttribute("aria-expanded", "true");
    expect(dialog()).toBeInTheDocument();
  });

  it("fills the Old Testament in 3 columns of 13 and the New Testament in 2 of 14 and 13, top to bottom", async () => {
    setup();
    await userEvent.click(trigger());
    const columnsOf = (name: string) =>
      Array.from(area(name).querySelectorAll(":scope > div > div")).map((column) =>
        Array.from(column.querySelectorAll("button")).map((b) => b.textContent ?? ""),
      );
    const ot = columnsOf("Altes Testament");
    expect(ot.map((column) => column.length)).toEqual([13, 13, 13]);
    expect(ot[0]?.[0]).toBe("1. Mose");
    expect(ot[0]?.[12]).toBe("Buch 13");
    expect(ot[1]?.[0]).toBe("Buch 14");
    expect(ot[2]?.[12]).toBe("Maleachi");
    const nt = columnsOf("Neues Testament");
    expect(nt.map((column) => column.length)).toEqual([14, 13]);
    expect(nt[0]?.[0]).toBe("Matthäus");
    expect(nt[0]?.[13]).toBe("2. Thessalonicher");
    expect(nt[1]?.[0]).toBe("Buch 54");
    expect(nt[1]?.[12]).toBe("Offenbarung");
  });

  it("marks the current book and chapter and focuses the chapter", async () => {
    setup();
    await userEvent.click(trigger());
    expect(book("Philipper")).toHaveAttribute("aria-current", "true");
    expect(book("Philipper")).toHaveAttribute("aria-pressed", "true");
    const current = screen.getByRole("link", { name: "Philipper 4" });
    expect(current).toHaveAttribute("aria-current", "page");
    expect(current).toHaveAttribute("href", "/bible/50/4");
    expect(current).toHaveFocus();
  });

  it("choosing a book exchanges the chapters only: no book moves", async () => {
    setup();
    await userEvent.click(trigger());
    const before = [...bookButtons("Altes Testament"), ...bookButtons("Neues Testament")];
    const names = before.map((b) => b.textContent);
    expect(chapterLinks()).toHaveLength(4);

    await userEvent.click(book("Psalmen"));
    expect(chapterLinks()).toHaveLength(150);
    expect(chapterLinks()[118]).toHaveAttribute("href", "/bible/19/119");
    let after = [...bookButtons("Altes Testament"), ...bookButtons("Neues Testament")];
    expect(after.map((b) => b.textContent)).toEqual(names);
    expect(after.every((b, i) => b === before[i])).toBe(true);
    expect(book("Psalmen")).toHaveAttribute("aria-pressed", "true");
    expect(book("Philipper")).toHaveAttribute("aria-pressed", "false");

    await userEvent.click(book("Philemon"));
    expect(chapterLinks()).toHaveLength(1);
    after = [...bookButtons("Altes Testament"), ...bookButtons("Neues Testament")];
    expect(after.every((b, i) => b === before[i])).toBe(true);
  });

  it("walks to Psalm 119 with the keyboard alone", async () => {
    setup();
    await userEvent.click(trigger());
    // from the current chapter back to the book, up to Psalmen (book 19), choose it
    await userEvent.keyboard("{ArrowUp}");
    expect(book("Philipper")).toHaveFocus();
    for (let i = 0; i < 31; i++) await userEvent.keyboard("{ArrowUp}");
    expect(book("Psalmen")).toHaveFocus();
    await userEvent.keyboard("{Enter}");
    expect(chapterLinks()).toHaveLength(150);
    // jsdom has no CSS: the back button of the narrow layout took the focus, on a wide screen it is hidden
    book("Psalmen").focus();
    await userEvent.tab();
    expect(screen.getByRole("link", { name: "Psalmen 1" })).toHaveFocus();
    for (let i = 0; i < 11; i++) await userEvent.keyboard("{ArrowDown}");
    expect(screen.getByRole("link", { name: "Psalmen 111" })).toHaveFocus();
    for (let i = 0; i < 8; i++) await userEvent.keyboard("{ArrowRight}");
    const target = screen.getByRole("link", { name: "Psalmen 119" });
    expect(target).toHaveFocus();
    expect(target).toHaveAttribute("href", "/bible/19/119");
  });

  it("follows the visual order with the arrow keys across the areas", async () => {
    setup();
    await userEvent.click(trigger());
    book("1. Mose").focus();
    await userEvent.keyboard("{ArrowDown}");
    expect(book("Buch 2")).toHaveFocus();
    await userEvent.keyboard("{ArrowRight}"); // same row, next column
    expect(book("Buch 15")).toHaveFocus();
    await userEvent.keyboard("{ArrowLeft}");
    expect(book("Buch 2")).toHaveFocus();
    book("Buch 13").focus();
    await userEvent.keyboard("{ArrowDown}"); // bottom of a column: top of the next
    expect(book("Buch 14")).toHaveFocus();
    book("Maleachi").focus();
    await userEvent.keyboard("{ArrowDown}"); // Old Testament continues in the New
    expect(book("Matthäus")).toHaveFocus();
    book("Offenbarung").focus();
    await userEvent.keyboard("{ArrowDown}"); // last book: the chapters
    expect(screen.getByRole("link", { name: "Philipper 1" })).toHaveFocus();
    await userEvent.keyboard("{ArrowUp}");
    expect(book("Philipper")).toHaveFocus();
  });

  it("Enter on a book chooses it", async () => {
    setup();
    await userEvent.click(trigger());
    book("Philemon").focus();
    await userEvent.keyboard("{Enter}");
    expect(book("Philemon")).toHaveAttribute("aria-pressed", "true");
    expect(chapterLinks()).toHaveLength(1);
  });

  it("Esc closes and returns the focus to the trigger", async () => {
    setup();
    await userEvent.click(trigger());
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(trigger()).toHaveFocus();
  });

  it("keeps the keys away from the reader while open", async () => {
    const onWindow = vi.fn();
    window.addEventListener("keydown", onWindow);
    setup();
    await userEvent.click(trigger());
    onWindow.mockClear();
    await userEvent.keyboard("{ArrowRight}{ArrowLeft}g{Escape}");
    expect(onWindow).not.toHaveBeenCalled();
    await userEvent.keyboard("{ArrowRight}");
    expect(onWindow).toHaveBeenCalledTimes(1);
    window.removeEventListener("keydown", onWindow);
  });

  it("closes on an outside click and when a chapter is chosen", async () => {
    setup();
    await userEvent.click(trigger());
    await userEvent.click(document.body);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    await userEvent.click(trigger());
    await userEvent.click(screen.getByRole("link", { name: "Philipper 2" }));
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("goes in two steps on a narrow screen: books, then chapters with a back button", async () => {
    setup();
    await userEvent.click(trigger());
    // the CSS (max-lg:hidden) hides the other step; the classes tell which one is shown
    const chapters = () => within(dialog()).getByRole("region", { name: /Kapitel von/ });
    expect(chapters()).toHaveClass("max-lg:hidden");
    expect(within(dialog()).queryByRole("button", { name: /Zurück zu den Büchern/ })).toBeNull();
    // the switch between the testaments
    const switchGroup = within(dialog()).getByRole("group", { name: "Altes und Neues Testament" });
    const ntTab = within(switchGroup).getByRole("button", { name: "Neues Testament" });
    const otTab = within(switchGroup).getByRole("button", { name: "Altes Testament" });
    expect(ntTab).toHaveAttribute("aria-pressed", "true");
    expect(area("Altes Testament")).toHaveClass("max-lg:hidden");
    await userEvent.click(otTab);
    expect(area("Altes Testament")).not.toHaveClass("max-lg:hidden");
    expect(area("Neues Testament")).toHaveClass("max-lg:hidden");

    await userEvent.click(book("Psalmen"));
    expect(chapters()).not.toHaveClass("max-lg:hidden");
    const back = within(dialog()).getByRole("button", { name: /Zurück zu den Büchern/ });
    await userEvent.click(back);
    expect(chapters()).toHaveClass("max-lg:hidden");
    expect(area("Altes Testament")).not.toHaveClass("max-lg:hidden");
  });

  it("shows English book names", async () => {
    await i18n.changeLanguage("en");
    setup();
    await userEvent.click(screen.getByRole("button", { name: /Philippians 4/ }));
    expect(within(dialog()).getByRole("button", { name: "2 Thessalonians" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Philippians 3" })).toHaveAttribute(
      "href",
      "/bible/50/3",
    );
  });

  it("uses the given link target for chapters", async () => {
    setup({ chapterHref: (ref) => `/edit/lemmas/${ref.bookId}/${ref.chapter}` });
    await userEvent.click(trigger());
    expect(screen.getByRole("link", { name: "Philipper 1" })).toHaveAttribute(
      "href",
      "/edit/lemmas/50/1",
    );
  });

  it("is disabled while the books load and says so when there are none", async () => {
    const { unmount } = setup({ books: undefined, currentBookId: undefined });
    expect(screen.getByRole("button", { name: "Bücher werden geladen …" })).toBeDisabled();
    unmount();
    setup({ books: [], currentBookId: undefined });
    await userEvent.click(screen.getByRole("button", { name: "Buch wählen" }));
    expect(screen.getByText("Keine Bücher verfügbar.")).toBeInTheDocument();
  });

  it("shows the content alone, always open, in inline mode", () => {
    setup({ mode: "inline", currentBookId: undefined, currentChapter: undefined });
    expect(screen.queryByRole("button", { name: /Philipper 4/ })).not.toBeInTheDocument();
    // without a current book the first one is chosen
    expect(screen.getByRole("link", { name: "1. Mose 1" })).toHaveAttribute("href", "/bible/1/1");
    expect(screen.getAllByRole("link")).toHaveLength(50);
  });

  describe("in the header", () => {
    it("names the target of the arrows and links to it", () => {
      setup({ placement: "header" });
      const previous = screen.getByRole("link", { name: "Vorheriges Kapitel: Philipper 3" });
      expect(previous).toHaveAttribute("href", "/bible/50/3");
      expect(previous).toHaveAttribute("title", "Vorheriges Kapitel: Philipper 3");
      // the next chapter is Colossians 1 (book 51, named by the fixture)
      expect(screen.getByRole("link", { name: "Nächstes Kapitel: Buch 51 1" })).toHaveAttribute(
        "href",
        "/bible/51/1",
      );
    });

    it("disables the arrows at the ends of the Bible", () => {
      const { unmount } = setup({ placement: "header", currentBookId: 1, currentChapter: 1 });
      expect(screen.queryByRole("link", { name: /Vorheriges Kapitel/ })).not.toBeInTheDocument();
      expect(screen.getByText("Kein vorheriges Kapitel").parentElement).toHaveAttribute(
        "aria-disabled",
        "true",
      );
      expect(screen.getByRole("link", { name: "Nächstes Kapitel: 1. Mose 2" })).toBeInTheDocument();
      unmount();
      setup({ placement: "header", currentBookId: 66, currentChapter: 22 });
      expect(screen.queryByRole("link", { name: /Nächstes Kapitel/ })).not.toBeInTheDocument();
      expect(screen.getByText("Kein nächstes Kapitel").parentElement).toHaveAttribute(
        "aria-disabled",
        "true",
      );
      expect(
        screen.getByRole("link", { name: "Vorheriges Kapitel: Offenbarung 21" }),
      ).toBeInTheDocument();
    });

    it("has no arrows on a page without a current chapter", () => {
      setup({ placement: "header", currentBookId: undefined, currentChapter: undefined });
      expect(screen.queryByText(/Kein vorheriges Kapitel/)).not.toBeInTheDocument();
    });
  });

  it("opening and choosing do not render the page around it", async () => {
    pageRenders = 0;
    render(
      <MemoryRouter>
        <Page />
      </MemoryRouter>,
    );
    expect(pageRenders).toBe(1);
    await userEvent.click(trigger());
    await userEvent.click(book("Psalmen"));
    await userEvent.keyboard("{Escape}");
    expect(pageRenders).toBe(1);
  });
});
