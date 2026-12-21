import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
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

  it("takes its Escape, so a page listening on the window (the open word of the reader) keeps its state", async () => {
    const trigger = setup();
    await userEvent.click(trigger);
    const seen: boolean[] = [];
    const onKey = (event: KeyboardEvent) => seen.push(event.defaultPrevented);
    window.addEventListener("keydown", onKey);
    await userEvent.keyboard("{Escape}");
    window.removeEventListener("keydown", onKey);
    expect(seen).toEqual([true]);
    expect(trigger).toHaveAttribute("aria-expanded", "false");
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

  describe("action entries", () => {
    function setupActions(onSelect = vi.fn()) {
      render(
        <MemoryRouter>
          <HeaderMenu
            label="Fassung"
            trigger={<span>Fassung</span>}
            items={[
              { key: "a", label: "Alt", role: "menuitemradio", checked: false, onSelect },
              { key: "b", label: "Neu", role: "menuitemradio", checked: true, onSelect },
              { key: "c", label: "Weitere", role: "menuitemcheckbox", checked: false, onSelect },
              { key: "d", label: "Aktion", onSelect },
            ]}
          />
        </MemoryRouter>,
      );
      return { onSelect, trigger: screen.getByRole("button", { name: "Fassung" }) };
    }

    it("runs the action, closes the menu and marks radio and checkbox entries", async () => {
      const { onSelect, trigger } = setupActions();
      await userEvent.click(trigger);
      expect(screen.getByRole("menuitemradio", { name: "Neu" })).toHaveAttribute(
        "aria-checked",
        "true",
      );
      expect(screen.getByRole("menuitemradio", { name: "Alt" })).toHaveAttribute(
        "aria-checked",
        "false",
      );
      expect(screen.getByRole("menuitemcheckbox", { name: "Weitere" })).toHaveAttribute(
        "aria-checked",
        "false",
      );
      expect(screen.getByRole("menuitem", { name: "Aktion" })).not.toHaveAttribute("aria-checked");
      await userEvent.click(screen.getByRole("menuitemradio", { name: "Alt" }));
      expect(onSelect).toHaveBeenCalledTimes(1);
      expect(screen.queryByRole("menu")).toBeNull();
    });

    it("opens from the keyboard on the checked entry and moves with the arrow keys", async () => {
      const { trigger } = setupActions();
      trigger.focus();
      await userEvent.keyboard("{Enter}");
      expect(screen.getByRole("menuitemradio", { name: "Neu" })).toHaveFocus();
      await userEvent.keyboard("{ArrowDown}");
      expect(screen.getByRole("menuitemcheckbox", { name: "Weitere" })).toHaveFocus();
      await userEvent.keyboard("{ArrowDown}{ArrowDown}");
      expect(screen.getByRole("menuitemradio", { name: "Alt" })).toHaveFocus();
      await userEvent.keyboard("{ArrowUp}");
      expect(screen.getByRole("menuitem", { name: "Aktion" })).toHaveFocus();
      await userEvent.keyboard("{Home}");
      expect(screen.getByRole("menuitemradio", { name: "Alt" })).toHaveFocus();
      await userEvent.keyboard("{End}");
      expect(screen.getByRole("menuitem", { name: "Aktion" })).toHaveFocus();
      await userEvent.keyboard("{Escape}");
      expect(screen.queryByRole("menu")).toBeNull();
      expect(trigger).toHaveFocus();
    });

    it("opens with the arrow down key on the trigger and chooses with Enter", async () => {
      const { onSelect, trigger } = setupActions();
      trigger.focus();
      await userEvent.keyboard("{ArrowDown}");
      expect(screen.getByRole("menuitemradio", { name: "Neu" })).toHaveFocus();
      await userEvent.keyboard("{Enter}");
      expect(onSelect).toHaveBeenCalledTimes(1);
    });
  });
});
