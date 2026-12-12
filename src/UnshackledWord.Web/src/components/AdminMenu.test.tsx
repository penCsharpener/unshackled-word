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

describe("Administration section of the header menu (useAdminMenuItems)", () => {
  it("offers Invitations and the admin log to admins", async () => {
    stubApi({ "GET /auth/me": () => json({ ...me, roles: ["user", "admin"] }) });
    renderMenu();
    await userEvent.click(await screen.findByRole("button", { name: /Ada/ }));
    expect(screen.getByText("Administration")).toBeInTheDocument();
    expect(screen.getByRole("menuitem", { name: "Initial setup" })).toHaveAttribute(
      "href",
      "/edit/setup",
    );
    expect(screen.getByRole("menuitem", { name: "Users" })).toHaveAttribute("href", "/admin/users");
    expect(screen.getByRole("menuitem", { name: "Invitations" })).toHaveAttribute(
      "href",
      "/admin/invitations",
    );
    expect(screen.getByRole("menuitem", { name: "Admin log" })).toHaveAttribute(
      "href",
      "/admin/log",
    );
    expect(screen.getByRole("menuitem", { name: "Settings" })).toHaveAttribute(
      "href",
      "/admin/settings",
    );
  });

  it("shows no admin section to maintainers", async () => {
    const fetchMock = stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["user", "maintainer"] }),
    });
    renderMenu();
    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    await userEvent.click(await screen.findByRole("button", { name: /Ada/ }));
    expect(screen.queryByText("Administration")).toBeNull();
    expect(screen.queryByRole("menuitem", { name: "Admin log" })).toBeNull();
  });

  it("shows no admin section when logged out", async () => {
    stubApi({ "GET /auth/me": () => new Response("", { status: 401 }) });
    renderMenu();
    await screen.findByRole("button", { name: "Menu" });
    await userEvent.click(screen.getByRole("button", { name: "Menu" }));
    expect(screen.queryByText("Administration")).toBeNull();
  });
});
