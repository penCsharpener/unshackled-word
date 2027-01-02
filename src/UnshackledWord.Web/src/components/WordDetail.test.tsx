import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render as renderPlain, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactElement } from "react";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { GetWordDetailResponse, OriginalReading, WordToken } from "@/lib/bible/types";
import { mockWordDetail } from "@/lib/bible/wordDetail.mock";
import { WordDetail, type WordDetailProps } from "./WordDetail";

const render = (ui: ReactElement) =>
  renderPlain(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <MemoryRouter>{ui}</MemoryRouter>
    </QueryClientProvider>,
  );

const word: WordToken = { id: 1, text: "Wort", senses: [] };

function setup(props: Partial<WordDetailProps> = {}) {
  const onRetry = vi.fn();
  render(<WordDetail word={word} status="success" onRetry={onRetry} {...props} />);
  return { onRetry };
}

const reading = (over: Partial<OriginalReading>): OriginalReading => ({
  stepWordId: 1,
  language: "greek",
  positionInVerse: 1,
  original: "x",
  strongs: "G1",
  ...over,
});

beforeEach(async () => {
  await i18n.changeLanguage("de");
});

describe("WordDetail", () => {
  it("shows the word while its detail loads", () => {
    setup({ status: "pending" });
    expect(screen.getByText("Grundtext wird geladen …")).toHaveAttribute("aria-busy", "true");
    expect(screen.getByText("„Wort“")).toBeInTheDocument();
  });

  it("shows an error and retries", async () => {
    const { onRetry } = setup({ status: "error" });
    expect(screen.getByRole("alert")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Erneut versuchen" }));
    expect(onRetry).toHaveBeenCalledOnce();
  });

  it("shows empty states without attribution", () => {
    setup({ detail: { wordId: 1, wordInContext: "Wort", positionInVerse: 1, readings: [] } });
    expect(
      screen.getByText("Dieses Wort ist noch keinem Grundtextwort zugeordnet."),
    ).toBeInTheDocument();
    expect(screen.queryByText(/STEPBible/)).toBeNull();
  });

  it("shows the added-word state", () => {
    setup({
      detail: {
        wordId: 1,
        wordInContext: "Wort",
        positionInVerse: 1,
        isAddedWord: true,
        readings: [],
      },
    });
    expect(screen.getByText(/der Übersetzer hat es ergänzt/)).toBeInTheDocument();
  });

  it("shows a Greek reading with decoded morphology and attribution", async () => {
    const detail = await mockWordDetail(
      { id: 1, text: "Wort", senses: [{ key: "G3056", form: "λόγος" }] },
      0,
    );
    setup({ detail });
    expect(screen.getByText("λόγος", { selector: "p" })).toHaveAttribute("lang", "grc");
    expect(screen.getByText("G3056")).toBeInTheDocument();
    expect(screen.getByText("Substantiv", { selector: "strong" })).toBeInTheDocument();
    expect(screen.getByText("Nominativ · Singular · maskulin")).toBeInTheDocument();
    expect(screen.getByText("N-NSM")).toBeInTheDocument();
    expect(screen.getByText(/STEPBible\.org/)).toBeInTheDocument();
  });

  it("shows the occurrence count and the top renderings", async () => {
    const detail = await mockWordDetail(
      { id: 1, text: "Wort", senses: [{ key: "G3056", form: "λόγος" }] },
      0,
    );
    setup({ detail });
    expect(screen.getByRole("link", { name: "Alle 137 Stellen" })).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "So übersetzt die Elberfelder λόγος im NT" }),
    ).toBeInTheDocument();
    expect(screen.getAllByRole("listitem").map((li) => li.textContent)).toEqual([
      "Wort112×",
      "Rede14×",
      "Lehre6×",
    ]);
  });

  it("shows several readings with word parts in order", () => {
    const detail: GetWordDetailResponse = {
      wordId: 1,
      wordInContext: "Menschensohn",
      positionInVerse: 1,
      readings: [
        reading({
          stepWordId: 2,
          positionInVerse: 2,
          original: "υἱός",
          strongs: "G5207",
          germanWordPart: "sohn",
        }),
        reading({
          stepWordId: 1,
          positionInVerse: 1,
          original: "ἄνθρωπος",
          strongs: "G444",
          germanWordPart: "Menschen",
        }),
      ],
    };
    setup({ detail });
    expect(screen.getByText("2 Grundtextwörter")).toBeInTheDocument();
    expect(screen.getByText("Wortteil „Menschen“")).toBeInTheDocument();
    expect(screen.getByText("Wortteil „sohn“")).toBeInTheDocument();
  });

  it("shows Hebrew right-to-left with morphemes", async () => {
    const detail = await mockWordDetail(
      { id: 1, text: "Anfang", senses: [{ key: "H7225G", form: "בְּרֵאשִׁית" }] },
      0,
    );
    setup({ detail });
    const original = screen.getByText("בְּרֵאשִׁית", { selector: "p" });
    expect(original).toHaveAttribute("dir", "rtl");
    expect(original).toHaveAttribute("lang", "he");
    expect(screen.getByText("Präfix")).toBeInTheDocument();
    expect(screen.getByText("Wortstamm")).toBeInTheDocument();
  });

  it("shows the sample badge", () => {
    setup({
      isSample: true,
      detail: { wordId: 1, wordInContext: "Wort", positionInVerse: 1, readings: [reading({})] },
    });
    expect(screen.getByText("Beispieldaten")).toBeInTheDocument();
  });

  it("is translated to English", async () => {
    await i18n.changeLanguage("en");
    const detail = await mockWordDetail(
      { id: 1, text: "Wort", senses: [{ key: "G3056", form: "λόγος" }] },
      0,
    );
    setup({ detail });
    expect(screen.getByText("noun", { selector: "strong" })).toBeInTheDocument();
    expect(screen.getByText("nominative · singular · masculine")).toBeInTheDocument();
  });

  describe("mapping provenance and phrase", () => {
    const base: GetWordDetailResponse = {
      wordId: 3,
      wordInContext: "Erde",
      positionInVerse: 3,
      readings: [reading({ language: "hebrew", original: "וְהָאָרֶץ", strongs: "H776G" })],
    };

    it("shows the AI badge, date and model, and no edit action without a handler", () => {
      setup({
        detail: {
          ...base,
          mapping: {
            source: "ai",
            model: "gemini-test",
            createdAt: "2026-03-14T10:00:00Z",
          },
        },
      });
      expect(screen.getByText("KI-Vorschlag")).toBeInTheDocument();
      expect(screen.getByText(/Zuordnung von der KI am 14\.03\.2026/)).toBeInTheDocument();
      expect(screen.getByText(/gemini-test/)).toBeInTheDocument();
      expect(screen.queryByRole("button", { name: "Zuordnung bearbeiten" })).toBeNull();
    });

    it("shows confirmed and manual badges", () => {
      const confirmed = {
        source: "ai" as const,
        createdAt: "2026-03-14T10:00:00Z",
        confirmedAt: "2026-10-02T08:30:00Z",
      };
      const { unmount } = render(
        <WordDetail
          word={word}
          status="success"
          detail={{ ...base, mapping: confirmed }}
          onRetry={vi.fn()}
        />,
      );
      expect(screen.getByText("Bestätigt")).toBeInTheDocument();
      expect(screen.getByText(/bestätigt am 02\.10\.2026/)).toBeInTheDocument();
      unmount();
      setup({
        detail: { ...base, mapping: { source: "human", createdAt: "2026-10-02T08:30:00Z" } },
      });
      expect(screen.getByText("Manuell")).toBeInTheDocument();
      expect(screen.getByText(/Zuordnung von Hand/)).toBeInTheDocument();
    });

    it("offers the edit action when a handler is given", async () => {
      const onEditMapping = vi.fn();
      setup({ detail: base, onEditMapping });
      await userEvent.click(screen.getByRole("button", { name: "Zuordnung bearbeiten" }));
      expect(onEditMapping).toHaveBeenCalledOnce();
    });

    it("shows the words translated together in verse order", () => {
      setup({
        detail: {
          ...base,
          coMappedWords: [
            { wordId: 1, wordInContext: "Und", positionInVerse: 1, relation: "sameOriginal" },
            { wordId: 2, wordInContext: "die", positionInVerse: 2, relation: "sameOriginal" },
          ],
        },
      });
      const line = screen.getByText("Gemeinsam übersetzt:");
      expect(line.textContent).toBe("Gemeinsam übersetzt: Und die Erde");
      expect(screen.getByText("Erde", { selector: "strong" })).toBeInTheDocument();
    });

    it("names the parent of an added word", () => {
      setup({
        detail: {
          wordId: 1,
          wordInContext: "Im",
          positionInVerse: 1,
          isAddedWord: true,
          readings: [],
          coMappedWords: [
            { wordId: 2, wordInContext: "Anfang", positionInVerse: 2, relation: "parent" },
          ],
        },
      });
      expect(screen.getByText(/der Übersetzer hat es zu „Anfang“ ergänzt/)).toBeInTheDocument();
    });

    it("shows hints and shared words per reading when there are several", () => {
      setup({
        detail: {
          wordId: 5,
          wordInContext: "Der",
          positionInVerse: 1,
          hints: ["manyOriginals"],
          coMappedWords: [
            {
              wordId: 6,
              wordInContext: "Hohepriester",
              positionInVerse: 2,
              relation: "sameOriginal",
            },
          ],
          readings: [
            reading({ stepWordId: 1, positionInVerse: 1, original: "ὁ", sharedWithWordIds: [6] }),
            reading({ stepWordId: 2, positionInVerse: 5, original: "τὸν", strongs: "G3588" }),
            reading({ stepWordId: 3, positionInVerse: 8, original: "τῶν", strongs: "G3588" }),
          ],
        },
      });
      expect(screen.getByRole("note")).toHaveTextContent(/Ungewöhnlich viele Grundtextwörter/);
      expect(screen.getByText("gemeinsam mit „Hohepriester“")).toBeInTheDocument();
    });

    it("is translated to English", async () => {
      await i18n.changeLanguage("en");
      setup({
        detail: { ...base, mapping: { source: "ai", createdAt: "2026-03-14T10:00:00Z" } },
        onEditMapping: vi.fn(),
      });
      expect(screen.getByText("AI suggestion")).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Edit mapping" })).toBeInTheDocument();
    });
  });

  it("shows the person or place and the text-variant hint only when the data has them", () => {
    setup({
      detail: {
        wordId: 1,
        wordInContext: "Paulus",
        positionInVerse: 1,
        hints: ["textVariants"],
        readings: [
          reading({
            strongs: "G3972G",
            entity: { kind: "person", name: "Sample", brief: "Sample brief." },
          }),
        ],
      },
    });
    expect(screen.getByText("Person:")).toBeInTheDocument();
    expect(screen.getByText("Sample, Sample brief.")).toHaveAttribute("lang", "en");
    expect(screen.getByRole("note")).toHaveTextContent("Textvarianten in diesem Vers");
  });

  it("omits the person/place line and the variant note without data", () => {
    setup({
      detail: { wordId: 1, wordInContext: "Wort", positionInVerse: 1, readings: [reading({})] },
    });
    expect(screen.queryByText("Person:")).not.toBeInTheDocument();
    expect(screen.queryByRole("note")).not.toBeInTheDocument();
  });

  it("links each reading with a Strong's number to its concordance page", () => {
    setup({
      detail: {
        wordId: 1,
        wordInContext: "Wort",
        positionInVerse: 1,
        readings: [reading({ strongs: "G0444" })],
      },
    });
    expect(screen.getByRole("link", { name: "Alle Stellen" })).toHaveAttribute(
      "href",
      "/bible/strongs/G444",
    );
  });

  describe("content order (roadmap 0039.1f)", () => {
    const full: GetWordDetailResponse = {
      wordId: 1,
      wordInContext: "Milde",
      positionInVerse: 1,
      mapping: { source: "ai", createdAt: "2026-03-14T10:00:00Z" },
      readings: [
        reading({
          original: "ξένον",
          transliteration: "xenon",
          gloss: "sample meaning",
          contextGloss: "sample here",
          morphology: { code: "A-NSN", partOfSpeech: "adjective", case: "nominative" },
          renderings: ["a", "b", "c", "d", "e"].map((word, i) => ({ word, count: 9 - i })),
          occurrenceCount: 35,
          lexicon: { strongs: "G1", lemma: "x", definition: "Sample definition" },
        }),
      ],
    };
    /** Whether the texts follow each other in the document. */
    const inOrder = (texts: string[]) => {
      const all = document.body.textContent ?? "";
      const at = texts.map((text) => all.indexOf(text));
      expect(at).not.toContain(-1);
      expect(at).toEqual([...at].sort((a, b) => a - b));
    };

    it("goes from the word over meaning, form and renderings to lexicon and mapping", () => {
      setup({ detail: full });
      inOrder([
        "ξένον",
        "xenon",
        "„Wort“",
        "sample here",
        "sample meaning",
        "Adjektiv",
        "Nominativ",
        "So übersetzt die Elberfelder",
        "Alle 35 Stellen",
        "Lexikon",
        "Sample definition",
        "KI-Vorschlag",
        "STEPBible",
      ]);
      expect(screen.getByText("Lexikon", { exact: false }).closest("details")).not.toHaveAttribute(
        "open",
      );
    });

    it("shows at most four renderings", () => {
      setup({ detail: full });
      expect(screen.getAllByRole("listitem")).toHaveLength(4);
    });

    it("leaves the general meaning out when it is the same, and a dash is no meaning", () => {
      const { unmount } = render(
        <WordDetail
          word={word}
          status="success"
          onRetry={vi.fn()}
          detail={{ ...full, readings: [reading({ gloss: "word", contextGloss: "Word" })] }}
        />,
      );
      expect(screen.getByText("Word")).toBeInTheDocument();
      expect(screen.queryByText("word")).toBeNull();
      unmount();
      setup({ detail: { ...full, readings: [reading({ gloss: "or, than", contextGloss: "–" })] } });
      expect(screen.getByText("or, than")).toBeInTheDocument();
      expect(screen.queryByText("–")).toBeNull();
    });

    it("shows the stem of a Hebrew verb first in the form", () => {
      setup({
        detail: {
          ...full,
          readings: [
            reading({
              language: "hebrew",
              morphology: {
                code: "HVqp3ms",
                partOfSpeech: "verb",
                stem: "qal",
                hebrewForm: "perfect",
                person: "third",
              },
            }),
          ],
        },
      });
      expect(screen.getByText("Verb", { selector: "strong" })).toBeInTheDocument();
      expect(screen.getByText(/^Qal · Perfekt/)).toBeInTheDocument();
    });

    it("shows word, meaning and form only in the summary", () => {
      setup({ detail: full, view: "summary" });
      inOrder(["ξένον", "sample here", "Adjektiv"]);
      expect(screen.queryByRole("link")).toBeNull();
      expect(screen.queryByText(/STEPBible/)).toBeNull();
    });

    it("names the person or place in the summary too, once", () => {
      const [first] = full.readings;
      if (!first) throw new Error("no reading");
      const entity = { kind: "person" as const, name: "Sample", brief: "Sample brief." };
      for (const view of ["summary", "full"] as const) {
        setup({ detail: { ...full, readings: [{ ...first, entity }] }, view });
        expect(screen.getAllByText("Person:")).toHaveLength(1);
        cleanup();
      }
    });

    it("says where a place lies, but not in the summary (roadmap 0048.3f)", () => {
      const [first] = full.readings;
      if (!first) throw new Error("no reading");
      const entity = {
        kind: "place" as const,
        name: "Zemaraim",
        brief: "a city",
        location: {
          certainty: "disputed" as const,
          candidates: [{ modernName: "Ras et Tahuneh", score: 400 }],
          sourceUrl: "https://www.openbible.info/geo/ancient/a811a10/zemaraim",
        },
      };
      const detail = { ...full, readings: [{ ...first, entity }] };
      setup({ detail });
      expect(screen.getByText(/Lage umstritten/)).toHaveTextContent("Vorschläge: Ras et Tahuneh");
      cleanup();
      setup({ detail, view: "summary" });
      expect(screen.getByText("Ort:")).toBeInTheDocument();
      expect(screen.queryByText(/Lage umstritten/)).toBeNull();
    });

    it("shows the Septuagint words after the form, in every reading but not in the summary (roadmap 0043.4f)", () => {
      const lxx = { source: "macula" as const, items: [{ greek: "ἀρχῇ", strongs: "G0746" }] };
      const [first] = full.readings;
      if (!first) throw new Error("no reading");
      const detail = {
        ...full,
        readings: [
          { ...first, lxx },
          reading({ stepWordId: 2, language: "hebrew", lxx }),
          reading({ stepWordId: 3 }),
        ],
      };
      setup({ detail });
      inOrder(["Nominativ", "Septuaginta", "ἀρχῇ", "So übersetzt die Elberfelder"]);
      expect(screen.getAllByText("Septuaginta:")).toHaveLength(2);
      cleanup();
      setup({ detail, view: "summary" });
      expect(screen.queryByText("Septuaginta:")).toBeNull();
    });

    it("lists no cross references: they have their own tool", () => {
      setup({
        detail: { ...full, crossReferences: [{ bibleBookId: 1, chapter: 1, verse: 1 }] },
      });
      expect(screen.queryByText(/Querverweise/)).toBeNull();
    });

    it("steps with the buttons and disables the end of the chapter", async () => {
      const onStep = vi.fn();
      setup({ detail: full, onStep, hasPrevious: true, hasNext: false });
      await userEvent.click(screen.getByRole("button", { name: "Voriges Wort" }));
      expect(onStep).toHaveBeenCalledExactlyOnceWith(-1);
      expect(screen.getByRole("button", { name: "Nächstes Wort" })).toBeDisabled();
    });
  });
});

describe("WordDetail speaker", () => {
  it("names the speaker with its colour and the others that may speak", () => {
    const { container } = render(
      <WordDetail
        word={word}
        status="success"
        onRetry={() => {}}
        view="summary"
        speaker={{ name: "Gott", color: "1", alternatives: ["Jeremia"] }}
      />,
    );
    expect(screen.getByText("Sprecher:")).toBeInTheDocument();
    expect(screen.getByText("Gott")).toBeInTheDocument();
    expect(screen.getByText("unsicher, auch: Jeremia")).toBeInTheDocument();
    expect(container.querySelector(".speaker-dot")).toHaveAttribute("data-color", "1");
  });

  it("has no dot without a colour and no second line without alternatives", () => {
    const { container } = render(
      <WordDetail
        word={word}
        status="success"
        onRetry={() => {}}
        speaker={{ name: "Petrus", alternatives: [] }}
      />,
    );
    expect(screen.getByText("Petrus")).toBeInTheDocument();
    expect(screen.queryByText(/unsicher/)).not.toBeInTheDocument();
    expect(container.querySelector(".speaker-dot")).toBeNull();
  });

  it("has no line for the narrator", () => {
    render(<WordDetail word={word} status="success" onRetry={() => {}} />);
    expect(screen.queryByText("Sprecher:")).not.toBeInTheDocument();
  });
});
