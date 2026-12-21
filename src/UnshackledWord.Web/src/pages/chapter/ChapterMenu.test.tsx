import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { ChapterMenu } from "./ChapterMenu";

const buttonRenders = vi.hoisted(() => ({ count: 0 }));
vi.mock("@/components/Button", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/Button")>();
  return {
    ...actual,
    Button: (props: Parameters<typeof actual.Button>[0]) => {
      buttonRenders.count++;
      return actual.Button(props);
    },
  };
});

beforeEach(() => i18n.changeLanguage("de"));
afterEach(cleanup);

const noop = () => {};
const open = () => userEvent.click(screen.getByRole("button", { name: "Kapitelmenü" }));
const labels = () =>
  screen
    .getAllByRole("menuitem")
    .concat(screen.queryAllByRole("menuitemcheckbox"), screen.queryAllByRole("menuitemradio"))
    .sort((a, b) => (a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1))
    .map((e) => e.textContent);

function ui(props: Partial<Parameters<typeof ChapterMenu>[0]> = {}) {
  return (
    <MemoryRouter>
      <ChapterMenu onNote={noop} {...props} />
    </MemoryRouter>
  );
}

/** Stands for the page: it re-renders on every hover, the menu gets the same props. */
function Host() {
  const [hovered, setHovered] = useState(0);
  return (
    <MemoryRouter>
      <output data-testid="hovered">{hovered}</output>
      <input aria-label="hover" onChange={() => setHovered((h) => h + 1)} />
      <ChapterMenu onNote={noop} />
    </MemoryRouter>
  );
}

describe("ChapterMenu", () => {
  it("offers the chapter note to everybody and nothing else to anonymous readers", async () => {
    render(ui());
    await open();
    expect(labels()).toEqual(["Notiz zum Kapitel"]);
  });

  it("adds reading progress for signed-in readers, as a checkbox", async () => {
    const onChange = vi.fn();
    render(ui({ tracking: { value: true, onChange } }));
    await open();
    expect(labels()).toEqual(["Notiz zum Kapitel", "Lesefortschritt"]);
    const item = screen.getByRole("menuitemcheckbox", { name: "Lesefortschritt" });
    expect(item).toHaveAttribute("aria-checked", "true");
    await userEvent.click(item);
    expect(onChange).toHaveBeenCalledWith(false);
  });

  it('adds "KI neu" only when the page passes the action', async () => {
    const onAiRedo = vi.fn();
    render(ui({ onAiRedo }));
    await open();
    await userEvent.click(screen.getByRole("menuitem", { name: "KI neu zuordnen …" }));
    expect(onAiRedo).toHaveBeenCalledTimes(1);
  });

  it("offers off and the tools of the chapter as one choice where there are no tabs", async () => {
    const onChange = vi.fn();
    render(
      ui({ tools: { mode: "original", onChange, lxxAvailable: true, syntaxAvailable: false } }),
    );
    await open();
    expect(screen.getByText("Studienwerkzeug (G)")).toBeInTheDocument();
    const radios = screen.getAllByRole("menuitemradio");
    expect(radios.map((r) => r.textContent)).toEqual([
      "Aus",
      "Verweise",
      "Grundtext",
      "LXX",
      "Ähnlich",
    ]);
    expect(radios.filter((r) => r.getAttribute("aria-checked") === "true")).toHaveLength(1);
    expect(screen.getByRole("menuitemradio", { name: "Grundtext" })).toHaveAttribute(
      "aria-checked",
      "true",
    );
    await userEvent.click(screen.getByRole("menuitemradio", { name: "Aus" }));
    expect(onChange).toHaveBeenCalledWith("off");
  });

  it("has no tool choice without the prop (the tabs of the left column do it)", async () => {
    render(ui());
    await open();
    expect(screen.queryByRole("menuitemradio")).toBeNull();
  });

  it("does not re-render while the page re-renders with the same props (render count)", async () => {
    render(<Host />);
    const before = buttonRenders.count;
    expect(before).toBeGreaterThan(0);
    await userEvent.type(screen.getByLabelText("hover"), "abc");
    expect(screen.getByTestId("hovered")).toHaveTextContent("3");
    expect(buttonRenders.count).toBe(before);
  });
});
