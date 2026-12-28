import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it } from "vitest";
import i18n from "@/i18n";
import type { LxxEquivalents } from "@/lib/bible/types";
import { LxxEquivalentLine } from "./LxxEquivalentLine";

const setup = (props: LxxEquivalents) =>
  render(
    <MemoryRouter>
      <LxxEquivalentLine {...props} />
    </MemoryRouter>,
  );

beforeEach(async () => {
  await i18n.changeLanguage("de");
});

describe("LxxEquivalentLine", () => {
  it("links the Greek words in Swete's spelling and names MACULA", () => {
    setup({
      source: "macula",
      items: [
        { original: "בְּ", greek: "ΕΝ", strongs: "G1722", ref: "Gen.1:1" },
        { original: "רֵאשִׁית", greek: "ΑΡΧΗ", strongs: "G0746", lxxWordId: 2, ref: "Gen.1:1" },
      ],
    });
    expect(screen.getByText("Septuaginta:")).toBeInTheDocument();
    const word = screen.getByRole("link", { name: "ΑΡΧΗ" });
    expect(word).toHaveAttribute("href", "/bible/strongs/G746");
    expect(word.closest("[lang]")).toHaveAttribute("lang", "grc");
    expect(word.closest("[lang]")).toHaveTextContent("ΕΝ ΑΡΧΗ");
    expect(screen.getByText("Zuordnung: MACULA, nicht von uns geprüft")).toBeInTheDocument();
    expect(screen.queryByText(/Rahlfs/)).toBeNull();
  });

  it("shows a differing Rahlfs reference once, in the notation of the language", async () => {
    const items = ["εὐκαιρίαις", "ἐν"].map((greek) => ({
      greek,
      ref: "Psa.9:22",
      refDiffers: true as const,
    }));
    setup({ source: "macula", items });
    expect(screen.getByText("(Rahlfs 9,22)")).toBeInTheDocument();
    expect(screen.queryByRole("link")).toBeNull();
    await i18n.changeLanguage("en");
    expect(await screen.findByText("(Rahlfs 9:22)")).toBeInTheDocument();
  });

  it("does not name MACULA for a confirmed link", () => {
    setup({ source: "confirmed", items: [{ greek: "γῆν", strongs: "G1093G" }] });
    expect(screen.getByRole("link")).toHaveAttribute("href", "/bible/strongs/G1093G");
    expect(screen.queryByText(/MACULA/)).toBeNull();
    expect(screen.getByText("Zuordnung: von uns geprüft")).toBeInTheDocument();
  });
});
