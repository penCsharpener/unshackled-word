import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import "@/i18n";
import { ReportList } from "./ReportList";

describe("ReportList", () => {
  it("renders nothing without entries", () => {
    const { container } = render(<ReportList label="Bücher" list={{ total: 0, items: [] }} />);
    expect(container).toBeEmptyDOMElement();
  });

  it("folds out texts and nodes under a heading with the count", async () => {
    render(
      <ReportList
        label="Bücher"
        list={{ total: 2, items: ["Eins", { key: "2", content: <a href="/books/2">Zwei</a> }] }}
      />,
    );
    const heading = screen.getByText("Bücher (2)");
    expect(heading.closest("details")).not.toHaveAttribute("open");
    await userEvent.click(heading);
    expect(heading.closest("details")).toHaveAttribute("open");
    expect(screen.getByRole("link", { name: "Zwei" })).toBeInTheDocument();
    expect(screen.getAllByRole("listitem")).toHaveLength(2);
  });

  it("says how many more there are, with a text of its own if given", () => {
    const list = { total: 1500, items: ["Eins"] };
    const { rerender } = render(<ReportList label="Bücher" list={list} />);
    expect(screen.getByText("Bücher (1.500)")).toBeInTheDocument();
    expect(screen.getByText("… und 1499 weitere")).toBeInTheDocument();
    rerender(<ReportList label="Bücher" list={list} moreText={(count) => `noch ${count}`} />);
    expect(screen.getByText("noch 1499")).toBeInTheDocument();
  });

  it("gets a touch target on request", () => {
    const list = { total: 1, items: ["Eins"] };
    const { rerender } = render(<ReportList label="Bücher" list={list} />);
    expect(screen.getByText("Bücher (1)")).not.toHaveClass("pointer-coarse:min-h-11");
    rerender(<ReportList label="Bücher" list={list} touch />);
    expect(screen.getByText("Bücher (1)")).toHaveClass("pointer-coarse:min-h-11");
  });
});
