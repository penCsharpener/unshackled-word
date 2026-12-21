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

  it("offers one switch per tool of the chapter in the order of the rows where there are no tabs", async () => {
    const onChange = vi.fn();
    render(
      ui({
        tools: {
          inline: ["original", "tsk"],
          onChange,
          lxxAvailable: true,
          syntaxAvailable: false,
        },
      }),
    );
    await open();
    expect(screen.getByText("Unter jedem Vers zeigen")).toBeInTheDocument();
    const boxes = screen.getAllByRole("menuitemcheckbox");
    expect(boxes.map((r) => r.textContent)).toEqual(["Grundtext", "LXX", "Verweise", "Ähnlich"]);
    expect(
      boxes.filter((r) => r.getAttribute("aria-checked") === "true").map((r) => r.textContent),
    ).toEqual(["Grundtext", "Verweise"]);
    await userEvent.click(screen.getByRole("menuitemcheckbox", { name: "LXX" }));
    expect(onChange).toHaveBeenCalledWith("lxx", true);
    // several can be on: the menu stays open
    expect(screen.getByRole("menu")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("menuitemcheckbox", { name: "Grundtext" }));
    expect(onChange).toHaveBeenLastCalledWith("original", false);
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
