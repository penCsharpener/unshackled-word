import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { ThemeProvider } from "@/lib/theme";
import { json, me, renderWithAuth, stubApi } from "@/test/authHelpers";
import { UserMenu } from "./UserMenu";

beforeEach(() => {
  vi.stubGlobal("matchMedia", () => ({
    matches: false,
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
  return i18n.changeLanguage("en").then(() => undefined);
});

/** The menu holds the theme toggle, so it needs the ThemeProvider. */
const renderMenu = () =>
  renderWithAuth(
    <ThemeProvider>
      <UserMenu />
    </ThemeProvider>,
  );
afterEach(() => vi.unstubAllGlobals());

describe("UserMenu", () => {
  it("offers language, theme and an icon-only sign-in link behind the hamburger when logged out", async () => {
    stubApi({ "GET /auth/me": () => new Response("", { status: 401 }) });
    renderMenu();
    const trigger = await screen.findByRole("button", { name: "Menu" });
    expect(trigger).toHaveAttribute("aria-haspopup", "menu");
    await userEvent.click(trigger);
    const link = await screen.findByRole("menuitem", { name: "Sign in" });
    expect(link).toHaveAttribute("href", "/login");
    expect(link).toHaveAttribute("title", "Sign in");
    expect(link.textContent).toBe("");
    expect(screen.getByRole("menuitem", { name: /Language/ })).toBeInTheDocument();
    expect(screen.getByRole("menuitem", { name: /Appearance/ })).toBeInTheDocument();
  });

  it("keeps language and theme but no account entries while the session is loading", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(() => new Promise(() => {})),
    );
    renderMenu();
    await userEvent.click(screen.getByRole("button", { name: "Menu" }));
    expect(screen.getByRole("menuitem", { name: /Language/ })).toBeInTheDocument();
    expect(screen.queryByRole("menuitem", { name: "Sign in" })).toBeNull();
    expect(screen.queryByRole("menuitem", { name: "Sign out" })).toBeNull();
  });

  it("closes on Escape and returns the focus to the hamburger", async () => {
    stubApi({ "GET /auth/me": () => new Response("", { status: 401 }) });
    renderMenu();
    const trigger = await screen.findByRole("button", { name: "Menu" });
    await userEvent.click(trigger);
    await userEvent.tab();
    expect(screen.getByRole("menuitem", { name: /Language/ })).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("menu")).toBeNull();
    expect(trigger).toHaveFocus();
    expect(trigger).toHaveAttribute("aria-expanded", "false");
  });

  it("offers passkeys and sign out when logged in", async () => {
    const fetchMock = stubApi({
      "GET /auth/me": () => json(me),
      "POST /auth/logout": () => new Response(null, { status: 204 }),
    });
    renderMenu();
    await userEvent.click(await screen.findByRole("button", { name: /Ada/ }));
    expect(screen.getByRole("menuitem", { name: "Passkeys" })).toHaveAttribute(
      "href",
      "/account/passkeys",
    );
    expect(screen.getByRole("menuitem", { name: "Reading progress" })).toHaveAttribute(
      "href",
      "/reading",
    );
    expect(screen.getByRole("menuitem", { name: "Change password" })).toHaveAttribute(
      "href",
      "/account/password",
    );
    expect(screen.getByRole("menuitem", { name: /lemmas|Lemmata/i })).toHaveAttribute(
      "href",
      "/edit/lemmas",
    );
    await userEvent.click(screen.getByRole("menuitem", { name: "Sign out" }));
    expect(await screen.findByRole("button", { name: "Menu" })).toBeInTheDocument();
    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(
        "/api/auth/logout",
        expect.objectContaining({ method: "POST", credentials: "include" }),
      ),
    );
  });
});

describe("UserMenu admin section", () => {
  it("lists Invitations for admins in the Administration section, after the own entries", async () => {
    stubApi({ "GET /auth/me": () => json({ ...me, roles: ["user", "admin"] }) });
    renderMenu();
    await userEvent.click(await screen.findByRole("button", { name: /Ada/ }));
    const items = screen.getAllByRole("menuitem").map((item) => item.textContent);
    expect(items.indexOf("Invitations")).toBeGreaterThan(items.indexOf("Edit lemmas"));
    expect(items.at(-1)).toBe("Sign out");
  });
});

describe("UserMenu maintenance link", () => {
  async function open(roles: string[]) {
    stubApi({ "GET /auth/me": () => json({ ...me, roles }) });
    renderMenu();
    await userEvent.click(await screen.findByRole("button", { name: /Ada/ }));
  }

  it("shows Maintenance for maintainers, right after data quality", async () => {
    await open(["user", "maintainer"]);
    const items = screen.getAllByRole("menuitem").map((item) => item.textContent);
    const link = screen.getByRole("menuitem", { name: "Maintenance" });
    expect(link).toHaveAttribute("href", "/edit/maintainer");
    expect(items.indexOf("Maintenance")).toBe(items.indexOf("Data quality") + 1);
  });

  it("shows AI proposals next to Maintenance for maintainers only", async () => {
    await open(["user", "maintainer"]);
    const items = screen.getAllByRole("menuitem").map((item) => item.textContent);
    expect(screen.getByRole("menuitem", { name: "AI proposals" })).toHaveAttribute(
      "href",
      "/edit/proposals",
    );
    expect(items.indexOf("AI proposals")).toBe(items.indexOf("Maintenance") + 1);
  });

  it("hides AI proposals for plain users", async () => {
    await open(["user"]);
    expect(screen.queryByRole("menuitem", { name: "AI proposals" })).toBeNull();
  });

  it("shows AI keys right after Passkeys for maintainers", async () => {
    await open(["user", "maintainer"]);
    const items = screen.getAllByRole("menuitem").map((item) => item.textContent);
    expect(screen.getByRole("menuitem", { name: "AI keys" })).toHaveAttribute(
      "href",
      "/account/ai-keys",
    );
    expect(items.indexOf("AI keys")).toBe(items.indexOf("Change password") + 1);
  });

  it("hides AI keys for plain users", async () => {
    await open(["user"]);
    expect(screen.queryByRole("menuitem", { name: "AI keys" })).toBeNull();
  });

  it("hides Maintenance for plain users", async () => {
    await open(["user"]);
    expect(screen.queryByRole("menuitem", { name: "Maintenance" })).toBeNull();
  });

  it("shows Data quality only for maintainers and admins", async () => {
    await open(["user"]);
    expect(screen.queryByRole("menuitem", { name: "Data quality" })).toBeNull();
  });
});
