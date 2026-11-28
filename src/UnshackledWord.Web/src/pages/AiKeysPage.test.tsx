import { screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { json, me, renderWithAuth, stubApi } from "@/test/authHelpers";
import { AiKeysPage } from "./AiKeysPage";

beforeEach(() => i18n.changeLanguage("de"));
afterEach(() => vi.unstubAllGlobals());

describe("AiKeysPage", () => {
  it("lists the profiles for a maintainer", async () => {
    stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["user", "maintainer"] }),
      "GET /auth/ai-keys": () =>
        json({
          storageEnabled: true,
          items: [
            {
              profile: "ollama",
              kind: "ollama",
              host: "ollama.com",
              keyRequired: true,
              hasKey: false,
            },
          ],
        }),
    });
    renderWithAuth(<AiKeysPage />, "/account/ai-keys");
    expect(await screen.findByRole("heading", { name: "KI-Schlüssel" })).toBeInTheDocument();
    expect(await screen.findByText("ollama · ollama.com")).toBeInTheDocument();
    expect(screen.getByText("kein Schlüssel")).toBeInTheDocument();
  });

  it("shows the role notice to plain users without calling the API", async () => {
    const fetchMock = stubApi({ "GET /auth/me": () => json({ ...me, roles: ["user"] }) });
    renderWithAuth(<AiKeysPage />, "/account/ai-keys");
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Eigene KI-Schlüssel können nur Maintainer und Admins hinterlegen.",
    );
    expect(fetchMock).not.toHaveBeenCalledWith("/api/auth/ai-keys", expect.anything());
  });
});
