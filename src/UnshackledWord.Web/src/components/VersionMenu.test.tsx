import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { VersionMenu } from "./VersionMenu";

const levels = [
  { level: 100, code: "elb1871", name: "Elberfelder 1871" },
  { level: 200, code: "elb2027", name: "Elberfelder 2027" },
  { level: 300, code: "einfach", name: "Einfache Sprache" },
];

beforeEach(() => i18n.changeLanguage("de"));
afterEach(cleanup);

function setup(value = 200, onChange = vi.fn()) {
  render(
    <MemoryRouter>
      <VersionMenu levels={levels} value={value} onChange={onChange} />
    </MemoryRouter>,
  );
  return onChange;
}

describe("VersionMenu", () => {
  it("lists the levels with the names of the API and marks the current one", async () => {
    setup();
    const trigger = screen.getByRole("button", { name: "Lesefassung: Elberfelder 2027" });
    // full name from 64rem, short name below, both in the trigger
    expect(trigger).toHaveTextContent("Elberfelder 2027");
    expect(trigger).toHaveTextContent("elb2027");
    await userEvent.click(trigger);
    expect(screen.getAllByRole("menuitemradio").map((r) => r.textContent)).toEqual(
      levels.map((l) => l.name),
    );
    expect(
      screen
        .getAllByRole("menuitemradio")
        .filter((r) => r.getAttribute("aria-checked") === "true")
        .map((r) => r.textContent),
    ).toEqual(["Elberfelder 2027"]);
  });

  it("reports the chosen level and not the current one again", async () => {
    const onChange = setup();
    await userEvent.click(screen.getByRole("button", { name: /^Lesefassung/ }));
    await userEvent.click(screen.getByRole("menuitemradio", { name: "Elberfelder 2027" }));
    expect(onChange).not.toHaveBeenCalled();
    await userEvent.click(screen.getByRole("button", { name: /^Lesefassung/ }));
    await userEvent.click(screen.getByRole("menuitemradio", { name: "Einfache Sprache" }));
    expect(onChange).toHaveBeenCalledWith(300);
  });

  it("is a menu with arrow keys and Escape", async () => {
    setup();
    screen.getByRole("button", { name: /^Lesefassung/ }).focus();
    await userEvent.keyboard("{Enter}");
    expect(screen.getByRole("menuitemradio", { name: "Elberfelder 2027" })).toHaveFocus();
    await userEvent.keyboard("{ArrowUp}");
    expect(screen.getByRole("menuitemradio", { name: "Elberfelder 1871" })).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("menu")).toBeNull();
  });

  it("renders nothing with fewer than two levels", () => {
    render(<VersionMenu levels={levels.slice(0, 1)} value={100} onChange={() => {}} />);
    expect(screen.queryByRole("button")).toBeNull();
  });
});
