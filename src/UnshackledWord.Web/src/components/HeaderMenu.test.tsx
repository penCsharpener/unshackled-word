import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import { HeaderMenu } from "./HeaderMenu";

function setup(route = "/") {
  render(
    <MemoryRouter initialEntries={[route]}>
      <HeaderMenu
        align="start"
        label="Unshackled Word – navigation"
        triggerTitle="v1.2.3"
        trigger={<span>Unshackled Word</span>}
        items={[
          { key: "bible", to: "/bible", label: "Bible" },
          { key: "about", to: "/about", label: "About" },
          { key: "users", to: "/admin/users", label: "Users", section: "Administration" },
        ]}
      />
      <a href="#outside">outside</a>
    </MemoryRouter>,
  );
  return screen.getByRole("button", { name: "Unshackled Word – navigation" });
}

describe("HeaderMenu", () => {
  it("opens from the trigger with the first entry going to the Bible", async () => {
    const trigger = setup();
    expect(trigger).toHaveAttribute("title", "v1.2.3");
    expect(trigger).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(trigger);
    expect(trigger).toHaveAttribute("aria-expanded", "true");
    const items = screen.getAllByRole("menuitem");
    expect(items[0]).toHaveTextContent("Bible");
    expect(items[0]).toHaveAttribute("href", "/bible");
    expect(screen.getByRole("menu")).toHaveClass("left-0");
  });

  it("labels a new section once, above its first item", async () => {
    await userEvent.click(setup());
    expect(screen.getAllByText("Administration")).toHaveLength(1);
  });

  it("closes on Escape and returns the focus to the trigger", async () => {
    const trigger = setup();
    await userEvent.click(trigger);
    await userEvent.tab();
    expect(screen.getByRole("menuitem", { name: "Bible" })).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("menu")).toBeNull();
    expect(trigger).toHaveFocus();
  });

  it("opens and closes with the keyboard (Enter on the trigger)", async () => {
    const trigger = setup();
    trigger.focus();
    await userEvent.keyboard("{Enter}");
    expect(screen.getByRole("menu")).toBeInTheDocument();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("menu")).toBeNull();
    expect(trigger).toHaveFocus();
  });

  it("closes when an entry is chosen", async () => {
    await userEvent.click(setup());
    await userEvent.click(screen.getByRole("menuitem", { name: "About" }));
    expect(screen.queryByRole("menu")).toBeNull();
  });

  it("closes on an outside click", async () => {
    await userEvent.click(setup());
    await userEvent.click(screen.getByText("outside"));
    expect(screen.queryByRole("menu")).toBeNull();
  });
});
