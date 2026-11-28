import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { json, me, renderWithAuth, stubApi } from "@/test/authHelpers";
import { UserMenu } from "./UserMenu";

beforeEach(() => i18n.changeLanguage("en"));
afterEach(() => vi.unstubAllGlobals());

describe("UserMenu", () => {
  it("shows a sign-in link when logged out", async () => {
    stubApi({ "GET /auth/me": () => new Response("", { status: 401 }) });
    renderWithAuth(<UserMenu />);
    const link = await screen.findByRole("link", { name: "Sign in" });
    expect(link).toHaveAttribute("href", "/login");
  });

  it("shows nothing while the session is loading", () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(() => new Promise(() => {})),
    );
    renderWithAuth(<UserMenu />);
    expect(screen.queryByRole("link")).toBeNull();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("offers passkeys and sign out when logged in", async () => {
    const fetchMock = stubApi({
      "GET /auth/me": () => json(me),
      "POST /auth/logout": () => new Response(null, { status: 204 }),
    });
    renderWithAuth(<UserMenu />);
    await userEvent.click(await screen.findByRole("button", { name: /Ada/ }));
    expect(screen.getByRole("menuitem", { name: "Passkeys" })).toHaveAttribute(
      "href",
      "/account/passkeys",
    );
    expect(screen.getByRole("menuitem", { name: /lemmas|Lemmata/i })).toHaveAttribute(
      "href",
      "/edit/lemmas",
    );
    await userEvent.click(screen.getByRole("menuitem", { name: "Sign out" }));
    expect(await screen.findByRole("link", { name: "Sign in" })).toBeInTheDocument();
    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(
        "/api/auth/logout",
        expect.objectContaining({ method: "POST", credentials: "include" }),
      ),
    );
  });
});

describe("UserMenu admin link", () => {
  it("no longer lists Invitations, even for admins", async () => {
    stubApi({ "GET /auth/me": () => json({ ...me, roles: ["user", "admin"] }) });
    renderWithAuth(<UserMenu />);
    await userEvent.click(await screen.findByRole("button", { name: /Ada/ }));
    expect(screen.queryByRole("menuitem", { name: "Invitations" })).toBeNull();
  });
});

describe("UserMenu maintenance link", () => {
  async function open(roles: string[]) {
    stubApi({ "GET /auth/me": () => json({ ...me, roles }) });
    renderWithAuth(<UserMenu />);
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
    expect(items.indexOf("AI keys")).toBe(items.indexOf("Passkeys") + 1);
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
