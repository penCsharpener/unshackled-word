import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { json, me, renderWithAuth, stubApi } from "@/test/authHelpers";
import { AdminSettingsPage } from "./AdminSettingsPage";

const admin = { ...me, roles: ["user", "admin"] };
const defaults = [
  { profile: "ollama-cloud", maxTokensPerRun: 1_500_000 },
  { profile: "ollama-cloud", model: "gemma4:31b", maxTokensPerRun: 400_000 },
  { profile: "local" },
];

beforeEach(() => i18n.changeLanguage("en"));
afterEach(() => vi.unstubAllGlobals());

describe("AdminSettingsPage", () => {
  it("shows the profile caps, saves a new cap and resets it", async () => {
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      const key = `${init?.method ?? "GET"} ${url.replace(/^\/api/, "")}`;
      if (key === "GET /auth/me") return json(admin);
      if (key === "GET /admin/settings/agent-token-cap")
        return json({ max: 1_000_000_000_000, profileDefaults: defaults });
      if (key === "PUT /admin/settings/agent-token-cap") {
        const value = JSON.parse(String(init?.body)).value;
        return json({
          ...(value === null ? {} : { value, updatedAt: "2026-12-12T10:00:00Z" }),
          max: 1_000_000_000_000,
          profileDefaults: defaults,
        });
      }
      return new Response("", { status: 404 });
    });
    vi.stubGlobal("fetch", fetchMock);

    renderWithAuth(<AdminSettingsPage />);
    expect(await screen.findByText("In effect: the caps of the profiles")).toBeInTheDocument();
    expect(screen.getByText("1,500,000")).toBeInTheDocument();
    expect(screen.getByText("no cap")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Reset to profile caps" })).toBeDisabled();

    const field = screen.getByLabelText("Tokens per run");
    await userEvent.type(field, "0");
    expect(
      screen.getByText("Please enter a whole number from 1 to 1,000,000,000,000."),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save" })).toBeDisabled();

    await userEvent.clear(field);
    await userEvent.type(field, "1000000000");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    expect(await screen.findByText(/In effect: 1,000,000,000 tokens per run/)).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Reset to profile caps" }));
    expect(await screen.findByText("In effect: the caps of the profiles")).toBeInTheDocument();

    await waitFor(() =>
      expect(
        fetchMock.mock.calls
          .filter(([, init]) => init?.method === "PUT")
          .map(([, init]) => JSON.parse(String(init?.body))),
      ).toEqual([{ value: 1_000_000_000 }, { value: null }]),
    );
  });

  it("tells non-admins they have no access", async () => {
    stubApi({ "GET /auth/me": () => json({ ...me, roles: ["user", "maintainer"] }) });
    renderWithAuth(<AdminSettingsPage />);
    expect(await screen.findByText("You do not have access to this page.")).toBeInTheDocument();
  });
});
