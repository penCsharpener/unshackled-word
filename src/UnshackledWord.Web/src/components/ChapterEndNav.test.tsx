import { cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import i18n from "@/i18n";
import { ChapterEndNav } from "./ChapterEndNav";

beforeEach(() => i18n.changeLanguage("de"));
afterEach(cleanup);

describe("ChapterEndNav", () => {
  it("names both neighbours and links to them", () => {
    render(
      <MemoryRouter>
        <ChapterEndNav
          previous={{ path: "/bible/50/3", label: "Philipper 3" }}
          next={{ path: "/bible/51/1", label: "Kolosser 1" }}
        />
      </MemoryRouter>,
    );
    const nav = screen.getByRole("navigation", { name: "Kapitelwechsel" });
    expect(nav).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Zurück: Philipper 3/ })).toHaveAttribute(
      "href",
      "/bible/50/3",
    );
    expect(screen.getByRole("link", { name: /Weiter: Kolosser 1/ })).toHaveAttribute(
      "href",
      "/bible/51/1",
    );
  });

  it("offers only one link at the ends of the Bible", () => {
    render(
      <MemoryRouter>
        <ChapterEndNav next={{ path: "/bible/1/2", label: "1. Mose 2" }} />
      </MemoryRouter>,
    );
    expect(screen.getAllByRole("link")).toHaveLength(1);
    expect(screen.getByRole("link", { name: /Weiter: 1. Mose 2/ })).toBeInTheDocument();
  });

  it("speaks English", async () => {
    await i18n.changeLanguage("en");
    render(
      <MemoryRouter>
        <ChapterEndNav previous={{ path: "/bible/50/3", label: "Philippians 3" }} />
      </MemoryRouter>,
    );
    expect(screen.getByRole("link", { name: /Back: Philippians 3/ })).toBeInTheDocument();
  });
});
