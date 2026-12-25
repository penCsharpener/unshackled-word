import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { SpeakerLegend, type SpeakerLegendProps } from "./SpeakerLegend";

beforeEach(() => i18n.changeLanguage("de"));

const legend = (props: Partial<SpeakerLegendProps>) =>
  render(<SpeakerLegend entries={[]} status="ready" mode="all" onRetry={() => {}} {...props} />);

describe("SpeakerLegend", () => {
  it("names the speakers with their colour and attributes the sources", () => {
    const { container } = legend({
      entries: [
        { key: "jesus", name: "Jesus", color: "jesus" },
        { key: "sadducees", name: "Sadduzäer", color: "3" },
      ],
    });
    expect(screen.getAllByRole("listitem").map((e) => e.textContent)).toEqual([
      "Jesus",
      "Sadduzäer",
    ]);
    expect(
      [...container.querySelectorAll(".speaker-dot")].map((e) => e.getAttribute("data-color")),
    ).toEqual(["jesus", "3"]);
    expect(screen.getByRole("link", { name: "Clear Bible" })).toHaveAttribute(
      "href",
      "https://github.com/Clear-Bible/speaker-quotations",
    );
    expect(screen.getByRole("link", { name: "Glyssen" })).toHaveAttribute(
      "href",
      "https://github.com/sillsdev/Glyssen",
    );
  });

  it("says that it loads", () => {
    legend({ status: "loading" });
    expect(screen.getByRole("status")).toHaveTextContent("Sprecher werden geladen …");
  });

  it.each([
    ["all", "In diesem Kapitel ist keine wörtliche Rede ausgezeichnet."],
    ["jesus", "In diesem Kapitel ist keine Rede von Jesus ausgezeichnet."],
  ] as const)("says that there is nothing to list (%s)", (mode, text) => {
    legend({ mode });
    expect(screen.getByText(text)).toBeInTheDocument();
  });

  it("offers a retry after an error", async () => {
    const onRetry = vi.fn();
    legend({ status: "error", onRetry });
    expect(screen.getByRole("alert")).toHaveTextContent(
      "Die Sprecher konnten nicht geladen werden.",
    );
    await userEvent.click(screen.getByRole("button", { name: "Erneut versuchen" }));
    expect(onRetry).toHaveBeenCalledOnce();
  });
});
