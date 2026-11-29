import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { WordTipCard } from "./WordTipCard";

describe("WordTipCard with syntax lines", () => {
  it("is a strip below the sticky header with only the syntax lines", () => {
    render(
      <WordTipCard
        id="tip"
        original="ὁ"
        lang="grc"
        syntax={{
          relation: "Artikel",
          elided: "Verb ergänzt",
          head: { label: "Bezugswort", targets: [{ form: "θεὸς", lang: "grc" }] },
          referents: {
            label: "bezieht sich auf",
            targets: [{ form: "λόγος", lang: "grc", where: "Joh 1,1" }],
          },
          referredBy: { label: "aufgegriffen von", targets: [], empty: "-" },
        }}
      />,
    );
    const tip = screen.getByRole("tooltip");
    expect(tip.className).toContain("word-tip-strip");
    expect(tip).not.toHaveAttribute("popover");
    expect(within(tip).getByText("Artikel")).toBeInTheDocument();
    expect(within(tip).getByText("(Verb ergänzt)")).toBeInTheDocument();
    expect(within(tip).getByText("θεὸς")).toHaveAttribute("lang", "grc");
    expect(within(tip).getByText("(Joh 1,1)")).toBeInTheDocument();
    expect(within(tip).getByText("-")).toBeInTheDocument();
  });

  it("shows a note for a word without syntax data", () => {
    render(
      <WordTipCard
        id="tip"
        original="τε"
        lang="grc"
        syntax={{ note: "nicht in MACULA (Nestle 1904)" }}
      />,
    );
    expect(screen.getByText("nicht in MACULA (Nestle 1904)")).toBeInTheDocument();
  });

  it("keeps the positioned card without syntax", () => {
    render(
      <WordTipCard
        id="tip"
        original="ὁ"
        lang="grc"
        position={{ x: 10, y: 20, above: false }}
        germanLabel="Deutsch"
        german="der"
      />,
    );
    expect(screen.getByRole("tooltip")).toHaveAttribute("popover", "manual");
    expect(screen.getByText("der")).toBeInTheDocument();
  });
});
