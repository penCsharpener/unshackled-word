import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { json, renderWithAuth, stubApi } from "@/test/authHelpers";
import { AiKeyManager } from "./AiKeyManager";

beforeEach(() => i18n.changeLanguage("en"));
afterEach(() => vi.unstubAllGlobals());

/** A fake value only; tests never use a real provider key. */
const FAKE_KEY = "fake-test-key-0000a1b2";

const ollama = { profile: "ollama", kind: "ollama", host: "ollama.com", keyRequired: true };
const local = { profile: "local", kind: "ollama", host: "localhost", keyRequired: false };
const stored = {
  ...ollama,
  hasKey: true,
  last4: "a1b2",
  createdAt: new Date().toISOString(),
};

describe("AiKeyManager", () => {
  it("shows the empty state when key storage is not configured", async () => {
    stubApi({
      "GET /auth/me": () => new Response("", { status: 401 }),
      "GET /auth/ai-keys": () => json({ storageEnabled: false, items: [] }),
    });
    renderWithAuth(<AiKeyManager />);
    expect(await screen.findByText("Key storage not set up")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Store" })).toBeNull();
  });

  it("lists profiles with kind, host and status", async () => {
    stubApi({
      "GET /auth/me": () => new Response("", { status: 401 }),
      "GET /auth/ai-keys": () =>
        json({
          storageEnabled: true,
          items: [
            { ...ollama, hasKey: false },
            { ...local, hasKey: false },
          ],
        }),
    });
    renderWithAuth(<AiKeyManager />);
    expect(await screen.findByText("ollama · ollama.com")).toBeInTheDocument();
    expect(screen.getByText("no key")).toBeInTheDocument();
    expect(screen.getByText("not needed")).toBeInTheDocument();
    expect(screen.getAllByRole("button", { name: "Store" })).toHaveLength(1);
  });

  it("stores a key, shows last four and clears the field", async () => {
    const fetchMock = stubApi({
      "GET /auth/me": () => new Response("", { status: 401 }),
      "GET /auth/ai-keys": () =>
        json({ storageEnabled: true, items: [{ ...ollama, hasKey: false }] }),
      "PUT /auth/ai-keys/ollama": () => json(stored),
    });
    renderWithAuth(<AiKeyManager />);
    await userEvent.click(await screen.findByRole("button", { name: "Store" }));
    const field = screen.getByLabelText("API key for ollama");
    expect(field).toHaveAttribute("type", "password");
    expect(field).toHaveAttribute("autocomplete", "off");
    expect(field).toHaveValue("");
    await userEvent.type(field, FAKE_KEY);
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByText("stored")).toBeInTheDocument();
    expect(screen.getByText("…a1b2 · created today")).toBeInTheDocument();
    expect(screen.queryByLabelText("API key for ollama")).toBeNull();
    const put = fetchMock.mock.calls.find(([, init]) => init?.method === "PUT");
    expect(JSON.parse(String(put?.[1]?.body))).toEqual({ apiKey: FAKE_KEY });

    await userEvent.click(screen.getByRole("button", { name: "Replace" }));
    expect(screen.getByLabelText("API key for ollama")).toHaveValue("");
  });

  it("shows the server's validation message and empties the field", async () => {
    stubApi({
      "GET /auth/me": () => new Response("", { status: 401 }),
      "GET /auth/ai-keys": () =>
        json({ storageEnabled: true, items: [{ ...ollama, hasKey: false }] }),
      "PUT /auth/ai-keys/ollama": () =>
        json({ errors: { apiKey: ["The key must not contain whitespace."] } }, 400),
    });
    renderWithAuth(<AiKeyManager />);
    await userEvent.click(await screen.findByRole("button", { name: "Store" }));
    await userEvent.type(screen.getByLabelText("API key for ollama"), FAKE_KEY);
    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The key must not contain whitespace.",
    );
    expect(screen.getByLabelText("API key for ollama")).toHaveValue("");
  });

  it("removes a key after confirming", async () => {
    let hasKey = true;
    const fetchMock = stubApi({
      "GET /auth/me": () => new Response("", { status: 401 }),
      "GET /auth/ai-keys": () =>
        json({ storageEnabled: true, items: [hasKey ? stored : { ...ollama, hasKey: false }] }),
      "DELETE /auth/ai-keys/ollama": () => {
        hasKey = false;
        return new Response(null, { status: 204 });
      },
    });
    renderWithAuth(<AiKeyManager />);
    await userEvent.click(await screen.findByRole("button", { name: "Remove" }));
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent("The key for ollama will be deleted.");
    await userEvent.click(within(dialog).getByRole("button", { name: "Remove" }));

    expect(await screen.findByText("no key")).toBeInTheDocument();
    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(
        "/api/auth/ai-keys/ollama",
        expect.objectContaining({ method: "DELETE" }),
      ),
    );
  });

  it("marks a rejected key", async () => {
    stubApi({
      "GET /auth/me": () => new Response("", { status: 401 }),
      "GET /auth/ai-keys": () =>
        json({ storageEnabled: true, items: [{ ...stored, lastFailure: "rejected" }] }),
    });
    renderWithAuth(<AiKeyManager />);
    expect(await screen.findByText("rejected")).toBeInTheDocument();
  });
});
