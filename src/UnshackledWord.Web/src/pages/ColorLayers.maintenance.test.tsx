import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { ColorLayer } from "@/lib/colorLayers/types";
import { json, me, stubApi } from "@/test/authHelpers";
import { ColorLayerPage } from "./ColorLayerPage";
import { ColorLayerSeedCard } from "./ColorLayerSeedCard";

const layer = (over: Partial<ColorLayer> = {}): ColorLayer => ({
  id: 3,
  name: "Meine Ebene",
  description: "Beschreibung der Ebene",
  mine: false,
  imported: false,
  hidden: false,
  inSeed: false,
  spanCount: 0,
  bulkTagCount: 0,
  styles: [],
  ...over,
});

const maintainer = { ...me, roles: ["user", "maintainer"] };

function show(
  element: ReactNode,
  handlers: Record<string, () => Response>,
  user: typeof me & { roles?: string[] } = maintainer,
) {
  const mock = stubApi({ "GET /auth/me": () => json(user), ...handlers });
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <ToastProvider>
        <MemoryRouter initialEntries={["/color-layers/3"]}>
          <AuthProvider>
            <Routes>
              <Route path="/color-layers/:id" element={element} />
            </Routes>
          </AuthProvider>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return (method: string) =>
    mock.mock.calls
      .filter(([, init]) => init?.method === method)
      .map(([url, init]) => ({
        url: url.replace(/^\/api/, ""),
        body: init?.body ? JSON.parse(init.body as string) : null,
      }));
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
});
afterEach(() => vi.unstubAllGlobals());

describe("colour layer page: maintainer controls (0044.11f)", () => {
  it("picks the layer for the seed", async () => {
    const user = userEvent.setup();
    const sent = show(<ColorLayerPage />, {
      "GET /colorLayers/3": () => json(layer()),
      "PUT /maintainer/colorLayers/3/seed": () => json(layer({ inSeed: true })),
    });
    const toggle = await screen.findByRole("switch", { name: "In den Seed aufnehmen" });
    expect(toggle).not.toBeChecked();
    await user.click(toggle);
    await waitFor(() => expect(toggle).toBeChecked());
    expect(sent("PUT")).toEqual([
      { url: "/maintainer/colorLayers/3/seed", body: { inSeed: true } },
    ]);
  });

  it("hides only with a reason and shows the layer again", async () => {
    const user = userEvent.setup();
    let hidden = false;
    const sent = show(<ColorLayerPage />, {
      "GET /colorLayers/3": () => json(layer({ hidden })),
      "PUT /maintainer/colorLayers/3/hidden": () => {
        hidden = !hidden;
        return json(layer({ hidden }));
      },
    });
    await user.click(await screen.findByRole("button", { name: "Ausblenden" }));
    const confirm = screen.getAllByRole("button", { name: "Ausblenden" }).at(-1) as HTMLElement;
    expect(confirm).toBeDisabled();
    await user.type(screen.getByRole("textbox", { name: "Begründung" }), " Werbung ");
    await user.click(confirm);
    await user.click(await screen.findByRole("button", { name: "Wieder einblenden" }));
    expect(await screen.findByRole("button", { name: "Ausblenden" })).toBeVisible();
    expect(sent("PUT").map((call) => call.body)).toEqual([
      { hidden: true, reason: "Werbung" },
      { hidden: false },
    ]);
  });

  it("gives nobody else the controls", async () => {
    show(<ColorLayerPage />, { "GET /colorLayers/3": () => json(layer()) }, me);
    await screen.findByRole("heading", { name: "Meine Ebene" });
    expect(screen.queryByRole("switch")).toBeNull();
    expect(screen.queryByRole("button", { name: "Ausblenden" })).toBeNull();
  });
});

describe("colour layer seed card (0044.11f)", () => {
  it("shows what will be exported and the dry run, and starts the export", async () => {
    const user = userEvent.setup();
    const sent = show(<ColorLayerSeedCard />, {
      "GET /colorLayers": () =>
        json({
          layers: [
            layer({ inSeed: true }),
            layer({ id: 4, name: "Ausgeblendet", inSeed: true, hidden: true }),
            layer({ id: 5, name: "Nicht gewählt" }),
          ],
        }),
      "GET /maintainer/seed/status": () => json({ imports: [] }),
      "GET /maintainer/colorLayers/seed/import/preview": () =>
        json({
          kind: "color-layers",
          action: "import",
          counts: { inserted: 1, conflicts: 2 },
          lists: {},
          reportFiles: [],
        }),
      "POST /maintainer/colorLayers/seed/export": () =>
        json(
          {
            id: "a",
            operation: "colorLayersSeedExport",
            kind: "color-layers",
            status: "running",
            log: [],
          },
          202,
        ),
    });
    expect(await screen.findByRole("link", { name: "Meine Ebene" })).toBeVisible();
    expect(screen.getByText(/Beschreibung der Ebene/)).toBeVisible();
    expect(screen.queryByText("Ausgeblendet")).toBeNull();
    expect(screen.queryByText("Nicht gewählt")).toBeNull();
    expect(await screen.findByText(/Ebenen 1 neu.*2 Konflikte/)).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Ebenen exportieren" }));
    expect(sent("POST").map((call) => call.url)).toEqual(["/maintainer/colorLayers/seed/export"]);
  });
});
