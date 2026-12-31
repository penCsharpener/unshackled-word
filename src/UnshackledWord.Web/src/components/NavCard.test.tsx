import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it } from "vitest";
import i18n from "@/i18n";
import { NavCard } from "./NavCard";

beforeEach(() => i18n.changeLanguage("de").then(() => undefined));

const renderCard = (count?: number) =>
  render(
    <MemoryRouter>
      <NavCard to="/edit/lxx" label="LXX prüfen" description="Strong-Nummern" count={count} />
    </MemoryRouter>,
  );

describe("NavCard", () => {
  it("is a link named by its label and described by its explanation", () => {
    renderCard();
    const link = screen.getByRole("link", { name: "LXX prüfen" });
    expect(link).toHaveAttribute("href", "/edit/lxx");
    expect(link).toHaveAccessibleDescription("Strong-Nummern");
    expect(link).not.toHaveTextContent("offen");
  });

  it.each([
    [23475, "23.475"],
    [267, "267"],
    [0, "0"],
  ])("names the count %i", (count, text) => {
    renderCard(count);
    expect(screen.getByRole("link", { name: `LXX prüfen ${text} offen` })).toBeInTheDocument();
    expect(screen.getByTitle(`${text} offen`)).toHaveClass(count ? "bg-accent" : "text-fg-muted");
  });

  it("names the count in English", async () => {
    await i18n.changeLanguage("en");
    renderCard(23475);
    expect(screen.getByRole("link", { name: "LXX prüfen 23,475 open" })).toBeInTheDocument();
  });
});
