import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { renderWithAuth, stubApi } from "@/test/authHelpers";
import { ChangePasswordPage } from "./ChangePasswordPage";

beforeEach(() => i18n.changeLanguage("en"));
afterEach(() => vi.unstubAllGlobals());

const me = () =>
  new Response(JSON.stringify({ userId: 1, email: "a@b.c", displayName: "Ada" }), {
    status: 200,
    headers: { "Content-Type": "application/json" },
  });

async function fill(current: string, next: string, repeat: string) {
  await userEvent.type(await screen.findByLabelText("Current password"), current);
  await userEvent.type(screen.getByLabelText("New password"), next);
  await userEvent.type(screen.getByLabelText("Repeat new password"), repeat);
  await userEvent.click(screen.getByRole("button", { name: "Change password" }));
}

describe("ChangePasswordPage", () => {
  it("rejects mismatching passwords before calling the API", async () => {
    const fetchMock = stubApi({ "GET /auth/me": me });
    renderWithAuth(<ChangePasswordPage />, "/account/password");
    await fill("old", "newpass1", "newpass2");
    expect(screen.getByRole("alert")).toHaveTextContent("do not match");
    expect(fetchMock.mock.calls.some(([url]) => url === "/api/auth/change-password")).toBe(false);
  });

  it("shows an API error", async () => {
    stubApi({
      "GET /auth/me": me,
      "POST /auth/change-password": () =>
        new Response(JSON.stringify({ errors: { currentPassword: ["Wrong password."] } }), {
          status: 400,
          headers: { "Content-Type": "application/json" },
        }),
    });
    renderWithAuth(<ChangePasswordPage />, "/account/password");
    await fill("old", "newpass1", "newpass1");
    expect(await screen.findByRole("alert")).toBeInTheDocument();
  });

  it("shows success and clears the fields", async () => {
    stubApi({
      "GET /auth/me": me,
      "POST /auth/change-password": () => new Response(null, { status: 204 }),
    });
    renderWithAuth(<ChangePasswordPage />, "/account/password");
    await fill("old", "newpass1", "newpass1");
    expect(await screen.findByText("Your password has been changed.")).toBeInTheDocument();
    expect(screen.getByLabelText("Current password")).toHaveValue("");
    expect(screen.getByLabelText("New password")).toHaveValue("");
  });
});
