import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import "@/i18n";
import type { BookText } from "@/lib/bible/bookSettings";
import { BookPageBar } from "./BookPageBar";

const bar = (texts: readonly BookText[]) =>
  render(
    <MemoryRouter>
      <BookPageBar label="Seite 1" canPrevious canNext onTurn={vi.fn()} texts={texts} />
    </MemoryRouter>,
  );

describe("BookPageBar", () => {
  it("writes short names on the text buttons and keeps the full ones accessible", () => {
    bar(["de", "original", "lxx"]);
    expect(screen.getByRole("button", { name: "Deutsch" })).toHaveTextContent(/^De$/);
    expect(screen.getByRole("button", { name: "Grundtext" })).toHaveTextContent(/^א$/);
    expect(screen.getByRole("button", { name: "LXX" })).toHaveTextContent(/^LXX$/);
  });

  it("shows an alpha for the Greek of the New Testament", () => {
    bar(["de", "original"]);
    expect(screen.getByRole("button", { name: "Grundtext" })).toHaveTextContent(/^α$/);
  });
});
