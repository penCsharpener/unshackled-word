import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import i18n from "@/i18n";
import { AboutPage } from "./AboutPage";

describe("AboutPage", () => {
  beforeEach(async () => {
    await i18n.changeLanguage("de");
  });

  it("shows purpose, features, roles, data quality and how to join", () => {
    render(<AboutPage />);
    for (const name of [
      "Worum es geht",
      "Was du hier findest",
      "Rollen",
      "Wie verlässlich die Daten sind",
      "Quellen",
      "Mitmachen",
    ]) {
      expect(screen.getByRole("heading", { level: 2, name })).toBeTruthy();
    }
    expect(screen.getByText(/kann Fehler enthalten/)).toBeTruthy();
  });

  it("lists both MACULA datasets with licence and GitHub links", () => {
    render(<AboutPage />);
    expect(screen.getByText(/MACULA Greek Linguistic Datasets/)).toBeTruthy();
    expect(screen.getByText(/MACULA Hebrew Linguistic Datasets/)).toBeTruthy();
    expect(screen.getByText(/Biblica, Lizenz CC BY 4\.0/)).toBeTruthy();
    const hrefs = screen.getAllByRole("link").map((link) => link.getAttribute("href"));
    expect(hrefs).toContain("https://github.com/Clear-Bible/macula-greek");
    expect(hrefs).toContain("https://github.com/Clear-Bible/macula-hebrew");
  });

  it("says that the Greek equivalents of MACULA Hebrew were changed (roadmap 0043)", () => {
    render(<AboutPage />);
    expect(screen.getByText(/mit dem Text von Swete abgeglichen/)).toBeTruthy();
  });

  it("names the Strong's dictionaries of Open Scriptures with licence and link", () => {
    render(<AboutPage />);
    expect(screen.getByText(/Strong-Wörterbücher \(Open Scriptures\)/)).toBeTruthy();
    expect(screen.getByText(/CC-BY-SA/)).toBeTruthy();
    const hrefs = screen.getAllByRole("link").map((link) => link.getAttribute("href"));
    expect(hrefs).toContain("https://github.com/openscriptures/strongs");
  });

  it("names the STEP lexicon and the licence of the German Strong's texts (roadmap 0036)", () => {
    render(<AboutPage />);
    expect(screen.getByText(/STEP-Lexikon \(STEPBible\.org, Tyndale House\)/)).toBeTruthy();
    expect(screen.getByText(/nicht unter CC0, sondern unter CC BY 4\.0/)).toBeTruthy();
    expect(screen.getByText(/ungeprüfte maschinelle Übersetzungen/)).toBeTruthy();
  });

  it("attributes the speaker data with licence and changes (roadmap 0041)", () => {
    render(<AboutPage />);
    expect(screen.getByText(/© 2023 by Clear Bible, Inc, Lizenz CC BY 4\.0/)).toBeTruthy();
    expect(screen.getByText(/Die Daten wurden geändert: auf die STEP-Wörter/)).toBeTruthy();
    expect(screen.getByText(/MIT-Lizenz, © SIL and Faith Comes By Hearing/)).toBeTruthy();
    const hrefs = screen.getAllByRole("link").map((link) => link.getAttribute("href"));
    expect(hrefs).toContain("https://github.com/Clear-Bible/speaker-quotations/");
    expect(hrefs).toContain("https://creativecommons.org/licenses/by/4.0/");
    expect(hrefs).toContain("/licenses/Glyssen-MIT.txt");
  });

  it("attributes the place locations with licence and changes (roadmap 0048)", () => {
    render(<AboutPage />);
    expect(screen.getByText(/stammt von OpenBible\.info, Lizenz CC BY 4\.0/)).toHaveTextContent(
      "Die Daten wurden geändert",
    );
    const hrefs = screen.getAllByRole("link").map((link) => link.getAttribute("href"));
    expect(hrefs).toContain("https://github.com/openbibleinfo/Bible-Geocoding-Data");
  });
});
