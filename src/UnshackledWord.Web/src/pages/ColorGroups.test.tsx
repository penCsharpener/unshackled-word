import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { ToastProvider } from "@/components/Toast";
import * as auth from "@/lib/auth/AuthContext";
import { bibleApi } from "@/lib/bible/api";
import { colorGroupApi } from "@/lib/colorLayers/groups";
import { ColorGroupPage } from "./ColorGroupPage";
import { ColorGroupsPage } from "./ColorGroupsPage";

const GROUP = { id: 1, name: "Flüche", keyCount: 1, ruleCount: 2, keys: ["H0779"] };

function open(path: string, roles: string[]) {
  vi.spyOn(auth, "useAuth").mockReturnValue({
    status: roles.length ? "authenticated" : "anonymous",
    user: roles.length ? { userId: 1, roles } : null,
  } as never);
  vi.spyOn(colorGroupApi, "list").mockResolvedValue([GROUP]);
  vi.spyOn(colorGroupApi, "get").mockResolvedValue(GROUP);
  vi.spyOn(bibleApi, "strongsSummary").mockResolvedValue({ lemma: "אָרַר" } as never);
  const router = createMemoryRouter(
    [
      { path: "/color-groups", element: <ColorGroupsPage /> },
      { path: "/color-groups/:id", element: <ColorGroupPage /> },
    ],
    { initialEntries: [path] },
  );
  render(
    <QueryClientProvider client={new QueryClient()}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
}

afterEach(() => vi.restoreAllMocks());

describe("word groups", () => {
  it("shows the lemmas to readers, without any way to change the group", async () => {
    open("/color-groups/1", []);
    expect(await screen.findByRole("link", { name: "אָרַר" })).toHaveAttribute("title", "H0779");
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("lets maintainers edit, but not delete a group in use", async () => {
    open("/color-groups/1", ["Maintainer"]);
    expect(await screen.findByRole("button", { name: "Löschen" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Speichern" })).toBeEnabled();
  });

  it("offers a new group to maintainers only", async () => {
    open("/color-groups", []);
    expect(await screen.findByRole("link", { name: "Flüche" })).toBeVisible();
    expect(screen.queryByRole("link", { name: "Neue Wortgruppe" })).toBeNull();
  });

  it("has its texts", async () => {
    open("/color-groups", ["Maintainer"]);
    expect(await screen.findByRole("link", { name: "Neue Wortgruppe" })).toBeVisible();
    expect(screen.getByRole("heading", { level: 1, name: "Wortgruppen" })).toBeVisible();
  });
});
