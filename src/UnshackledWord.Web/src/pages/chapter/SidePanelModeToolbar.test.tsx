import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { SidePanelMode } from "@/lib/bible/sidePanel";
import { SidePanelModeToolbar } from "./SidePanelModeToolbar";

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

function Host() {
  const [mode, setMode] = useState<SidePanelMode>("off");
  return (
    <>
      <SidePanelModeToolbar mode={mode} onModeChange={setMode} lxxAvailable syntaxAvailable />
      <output data-testid="mode">{mode}</output>
    </>
  );
}

const noop = () => {};

/** A parent with its own state (like the page on a word hover) that passes the toolbar unchanged props. */
function Parent() {
  const [hovered, setHovered] = useState(0);
  return (
    <>
      <SidePanelModeToolbar mode="tsk" onModeChange={noop} lxxAvailable syntaxAvailable />
      <output data-testid="hovered">{hovered}</output>
      <input aria-label="hover" onChange={() => setHovered((h) => h + 1)} />
    </>
  );
}

describe("SidePanelModeToolbar", () => {
  it("offers one pressed-state icon button per available content mode, without an off button", () => {
    render(
      <SidePanelModeToolbar mode="lxx" onModeChange={() => {}} lxxAvailable syntaxAvailable />,
    );
    const lxx = screen.getByRole("button", { name: "Septuaginta (Swete) zeigen (G)" });
    expect(lxx).toHaveAttribute("aria-pressed", "true");
    expect(lxx).toHaveAttribute("title", "Septuaginta (Swete) zeigen (G)");
    expect(screen.getByRole("button", { name: "Grundtext zeigen (G)" })).toHaveAttribute(
      "aria-pressed",
      "false",
    );
    expect(screen.getByRole("button", { name: "Satzbau zeigen (G)" })).toBeInTheDocument();
    expect(screen.getAllByRole("button")).toHaveLength(5);
    expect(
      screen.queryByRole("button", { name: "Randspalte ausblenden (G)" }),
    ).not.toBeInTheDocument();
  });

  it("has no LXX button in New Testament chapters and no Satzbau button without MACULA data", () => {
    render(
      <SidePanelModeToolbar
        mode="off"
        onModeChange={() => {}}
        lxxAvailable={false}
        syntaxAvailable={false}
      />,
    );
    expect(screen.getByRole("button", { name: "Grundtext zeigen (G)" })).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Septuaginta (Swete) zeigen (G)" }),
    ).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Satzbau zeigen (G)" })).not.toBeInTheDocument();
    for (const button of screen.getAllByRole("button")) {
      expect(button).toHaveAttribute("aria-pressed", "false");
    }
  });

  it("chooses a mode and turns it off with a second press, also by keyboard", async () => {
    const user = userEvent.setup();
    render(<Host />);
    await user.click(screen.getByRole("button", { name: "Grundtext zeigen (G)" }));
    expect(screen.getByTestId("mode")).toHaveTextContent("original");
    expect(screen.getByRole("button", { name: "Grundtext zeigen (G)" })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    await user.click(screen.getByRole("button", { name: "Grundtext zeigen (G)" }));
    expect(screen.getByTestId("mode")).toHaveTextContent("off");
    screen.getByRole("button", { name: "Satzbau zeigen (G)" }).focus();
    await user.keyboard("{Enter}");
    expect(screen.getByTestId("mode")).toHaveTextContent("syntax");
  });

  it("does not re-render when the parent re-renders with the same props (render count)", async () => {
    const user = userEvent.setup();
    render(<Parent />);
    const before = buttonRenders.count;
    expect(before).toBeGreaterThan(0);
    await user.type(screen.getByRole("textbox", { name: "hover" }), "ab");
    expect(screen.getByTestId("hovered")).toHaveTextContent("2");
    expect(buttonRenders.count).toBe(before);
  });
});
