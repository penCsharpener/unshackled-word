import { act, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { buildSyntaxIndex, createSyntaxHoverStore } from "@/lib/bible/syntaxHover";
import type {
  BibleStructureBook,
  GetChapterOriginalsResponse,
  GetSyntaxChapterResponse,
  SyntaxTarget,
  VerseMappingOriginalWord,
} from "@/lib/bible/types";
import { SyntaxVerse } from "./SyntaxVerse";

const books: BibleStructureBook[] = [
  {
    id: 43,
    testament: "nt",
    nameDe: "Johannes",
    nameEn: "John",
    abbreviationDe: "Joh",
    abbreviationEn: "John",
    versesPerChapter: [51],
  },
];

const target = (stepWordId: number | undefined, verse: number, form: string): SyntaxTarget => ({
  stepWordId,
  bibleBookId: 43,
  chapter: 1,
  verse,
  form,
});

const word = (id: number, position: number, original: string): VerseMappingOriginalWord => ({
  id,
  position,
  original,
});

// John 1:1 (λόγος 15) and 1:3 (αὐτοῦ 33 refers to λόγος); 36 has no MACULA counterpart
const steps1 = [word(14, 1, "ὁ"), word(15, 2, "λόγος")];
const steps3 = [word(31, 1, "πάντα"), word(33, 2, "αὐτοῦ,"), word(36, 3, "τε")];
const syntax: GetSyntaxChapterResponse = {
  bibleBookId: 43,
  chapter: 1,
  language: "greek",
  verses: [
    {
      hebRefId: 1,
      verse: 1,
      words: [
        { stepWordId: 14, relation: "det", head: target(15, 1, "λόγος") },
        { stepWordId: 15, relation: "s" },
      ],
    },
    {
      hebRefId: 3,
      verse: 3,
      words: [
        { stepWordId: 31, relation: "s", head: target(33, 3, "αὐτοῦ,") },
        {
          stepWordId: 33,
          relation: "prep",
          head: target(undefined, 2, "ἐγένετο"),
          referents: [target(15, 1, "λόγος")],
          subjectRefs: [target(5000, 4, "Ἰησοῦς")],
        },
      ],
    },
  ],
};
const originals: GetChapterOriginalsResponse = {
  bibleBookId: 43,
  chapter: 1,
  language: "greek",
  verses: [
    { verse: 1, words: steps1, links: [] },
    { verse: 3, words: steps3, links: [] },
  ],
};

function setup(verse: 1 | 3 = 3) {
  const store = createSyntaxHoverStore(buildSyntaxIndex(syntax, originals));
  const onNavigate = vi.fn();
  const words = syntax.verses.find((v) => v.verse === verse)?.words ?? [];
  const view = render(
    <SyntaxVerse
      verse={verse}
      bookId={43}
      chapter={1}
      language="greek"
      steps={verse === 1 ? steps1 : steps3}
      words={words}
      store={store}
      books={books}
      onNavigate={onNavigate}
    />,
  );
  return { store, onNavigate, ...view };
}

/** The word button (the tip repeats the word text, so a text query would find two). */
const wordBtn = (text: string) => screen.getByRole("button", { name: new RegExp(`^${text},`) });

beforeEach(async () => {
  await i18n.changeLanguage("de");
});

describe("SyntaxVerse", () => {
  it("shows the words with the relation under each", () => {
    setup(1);
    expect(wordBtn("ὁ")).toBeInTheDocument();
    expect(screen.getByText("Artikel")).toBeInTheDocument();
    expect(screen.getByText("Subjekt")).toBeInTheDocument();
  });

  it("shows heads, referents and subjects outside the verse as chips", () => {
    setup(3);
    expect(screen.getByRole("button", { name: /→ Joh 1,2/ })).toBeInTheDocument();
    const referent = screen.getByRole("button", { name: /bezieht sich auf Joh 1,1 λόγος/ });
    expect(referent).toHaveAttribute("data-kind", "referent");
    expect(screen.getByRole("button", { name: /Subjekt: Joh 1,4/ })).toHaveAttribute(
      "data-kind",
      "subject",
    );
  });

  it("draws an arc from the dependent to the head inside the verse", () => {
    const { container } = setup(1);
    const arcs = container.querySelectorAll('.syntax-arcs path[data-kind="arc"]');
    expect(arcs).toHaveLength(1);
    expect(arcs[0]).toHaveAttribute("marker-end");
  });

  it("shows no chip for an arc inside the verse", () => {
    setup(1);
    expect(screen.queryByRole("button", { name: /→/ })).not.toBeInTheDocument();
  });

  it("names the target of a chip in English", async () => {
    await i18n.changeLanguage("en");
    setup(3);
    expect(screen.getByRole("button", { name: /refers to John 1:1 λόγος/ })).toBeInTheDocument();
  });

  it("calls onNavigate with the target of the chip", async () => {
    const { onNavigate } = setup(3);
    await userEvent.click(screen.getByRole("button", { name: /bezieht sich auf Joh 1,1/ }));
    expect(onNavigate).toHaveBeenCalledWith(target(15, 1, "λόγος"));
  });

  it("shows a word without a MACULA counterpart muted, with the note", () => {
    setup(3);
    const muted = wordBtn("τε");
    expect(muted.className).toContain("text-fg-muted");
    expect(muted.className).toContain("decoration-mark-variant");
    expect(muted).toHaveAccessibleDescription("nicht in MACULA (Nestle 1904)");
  });

  it("shows the empty state and still the muted words", () => {
    const store = createSyntaxHoverStore();
    render(
      <SyntaxVerse
        verse={24}
        bookId={43}
        chapter={1}
        language="greek"
        steps={[word(1, 1, "Ἡ")]}
        words={[]}
        store={store}
        onNavigate={vi.fn()}
      />,
    );
    expect(screen.getByText("Für diesen Vers liegen keine Satzbau-Daten vor.")).toBeInTheDocument();
    expect(wordBtn("Ἡ").className).toContain("text-fg-muted");
  });

  it("marks head and self on hover, with the tip below the sticky header", async () => {
    const { store } = setup(1);
    const user = userEvent.setup();
    await user.hover(wordBtn("ὁ"));
    expect(wordBtn("ὁ").className).toContain("bg-mark-linked");
    expect(wordBtn("λόγος").className).toContain("bg-mark-same");
    const tip = screen.getByRole("tooltip");
    expect(tip.className).toContain("word-tip-strip");
    expect(within(tip).getByText("Artikel")).toBeInTheDocument();
    expect(within(tip).getByText("Bezugswort:")).toBeInTheDocument();
    await user.unhover(wordBtn("ὁ"));
    expect(screen.queryByRole("tooltip")).not.toBeInTheDocument();
    expect(store.hovered()).toBeUndefined();
  });

  it("shows the referent and the implied subject in the tip", async () => {
    setup(3);
    await userEvent.hover(wordBtn("αὐτοῦ,"));
    const tip = screen.getByRole("tooltip");
    expect(within(tip).getByText("bezieht sich auf:")).toBeInTheDocument();
    expect(within(tip).getByText("λόγος")).toBeInTheDocument();
    expect(within(tip).getByText(/Joh 1,1/)).toBeInTheDocument();
    expect(within(tip).getByText("Subjekt:")).toBeInTheDocument();
  });

  it("shows who takes up a word in another verse", async () => {
    const { store } = setup(1);
    await userEvent.hover(wordBtn("λόγος"));
    expect(within(screen.getByRole("tooltip")).getByText("aufgegriffen von:")).toBeInTheDocument();
    // the referring αὐτοῦ in verse 3 is a "ref" of the hovered word
    expect(store.marksFor(3).get(33)).toBe("ref");
  });

  it("shows the note for a muted word on hover", async () => {
    setup(3);
    await userEvent.hover(wordBtn("τε"));
    expect(
      within(screen.getByRole("tooltip")).getByText("nicht in MACULA (Nestle 1904)"),
    ).toBeInTheDocument();
  });

  it("marks on keyboard focus too", () => {
    setup(1);
    act(() => wordBtn("ὁ").focus());
    expect(wordBtn("ὁ").className).toContain("bg-mark-linked");
  });

  it("flashes the word a chip points at", () => {
    const { store } = setup(1);
    act(() => store.flash(15));
    expect(wordBtn("λόγος").className).toContain("bg-accent");
  });

  it("runs Hebrew right to left and the labels left to right", () => {
    const store = createSyntaxHoverStore();
    const { container } = render(
      <SyntaxVerse
        verse={1}
        bookId={1}
        chapter={1}
        language="hebrew"
        steps={[word(1, 1, "בָּרָא")]}
        words={[{ stepWordId: 1, relation: "v" }]}
        store={store}
        onNavigate={vi.fn()}
      />,
    );
    expect(container.querySelector('[dir="rtl"]')).not.toBeNull();
    expect(screen.getByText("Prädikat")).toHaveAttribute("dir", "ltr");
  });

  it("names the WLC for a Hebrew word without a MACULA counterpart", () => {
    render(
      <SyntaxVerse
        verse={1}
        bookId={1}
        chapter={1}
        language="hebrew"
        steps={[word(1, 1, "בָּרָא"), word(2, 2, "אֱלֹהִים")]}
        words={[{ stepWordId: 1, relation: "v" }]}
        store={createSyntaxHoverStore()}
        onNavigate={vi.fn()}
      />,
    );
    expect(wordBtn("אֱלֹהִים")).toHaveAccessibleDescription("nicht in MACULA (WLC)");
  });
});
