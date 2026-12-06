import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { json, stubApi } from "@/test/authHelpers";
import { CompositionCoverage } from "./CompositionCoverage";

beforeEach(() => {
  i18n.changeLanguage("de");
});
afterEach(() => vi.unstubAllGlobals());

const sources = (text: number, vocab: number, ai: number, human: number) => [
  { source: "text-parse", confirmed: text, proposed: 0 },
  { source: "vocab", confirmed: vocab, proposed: 0 },
  { source: "ai", confirmed: ai, proposed: 5 },
  { source: "human", confirmed: human, proposed: 0 },
];

const greek = {
  language: "greek",
  lexicon: 5523,
  links: 3000,
  primitive: 800,
  foreign: 100,
  unknown: 123,
  proposed: 500,
  unchecked: 1000,
  openProposals: 520,
  sources: sources(2800, 150, 40, 10),
};
const hebrew = {
  language: "hebrew",
  lexicon: 8674,
  links: 10,
  primitive: 0,
  foreign: 0,
  unknown: 0,
  proposed: 0,
  unchecked: 8664,
  openProposals: 0,
  sources: sources(10, 0, 0, 0),
};

function renderCoverage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <CompositionCoverage />
    </QueryClientProvider>,
  );
}

describe("CompositionCoverage", () => {
  it("shows four tiles per language that add up to the lexicon", async () => {
    stubApi({
      "GET /maintainer/composition/status": () =>
        json({ languages: [greek, hebrew], checkKeysOutsideLexicon: 0 }),
    });
    renderCoverage();

    const section = await screen.findByRole("region", { name: "Griechisch" });
    expect(
      within(section).getByRole("heading", { name: "Griechisch · 5.523 Einträge" }),
    ).toBeInTheDocument();
    expect(within(section).getByText("3.000")).toBeInTheDocument(); // confirmed with parts
    expect(within(section).getByText("500")).toBeInTheDocument(); // proposed
    expect(within(section).getByText("1.023")).toBeInTheDocument(); // without data: 800 + 100 + 123
    expect(
      within(section).getByText("Grundwort 800 · Fremdwort 100 · unbekannt 123"),
    ).toBeInTheDocument();
    expect(within(section).getByText("1.000")).toBeInTheDocument(); // unchecked
    // 3000 + 1023 + 500 + 1000 = 5523 = lexicon
    expect(
      within(section).getByText(
        "Summe 5.523 = Lexikon 5.523 · bestätigt nach Quelle: Text 2.800 · Vokabeln 150 · KI 40 · manuell 10",
      ),
    ).toBeInTheDocument();
    expect(within(section).getByRole("progressbar", { name: "geprüft" })).toHaveAttribute(
      "value",
      "4023",
    );
    expect(screen.getByRole("region", { name: "Hebräisch" })).toBeInTheDocument();
    expect(screen.queryByRole("note")).not.toBeInTheDocument();
  });

  it("names check rows of keys outside the lexicon and reports a load failure", async () => {
    stubApi({
      "GET /maintainer/composition/status": () =>
        json({ languages: [{ ...greek, language: "aramaic" }], checkKeysOutsideLexicon: 4 }),
    });
    renderCoverage();
    expect(await screen.findByRole("region", { name: "Aramäisch" })).toBeInTheDocument();
    expect(screen.getByRole("note")).toHaveTextContent("4 Prüfzeilen gehören zu Schlüsseln");
  });

  it("shows an error when the coverage cannot be loaded", async () => {
    stubApi({});
    renderCoverage();
    expect(
      await screen.findByText("Die Abdeckung konnte nicht geladen werden."),
    ).toBeInTheDocument();
  });
});
