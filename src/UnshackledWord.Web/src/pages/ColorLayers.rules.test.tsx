import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { ColorHit, ColorLayer, ColorRule, ColorRulePreview } from "@/lib/colorLayers/types";
import { json, me, stubApi } from "@/test/authHelpers";
import { ColorLayerPage } from "./ColorLayerPage";

// a hit row builds its words anew, so one count per render of the row
const samples = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/ColorStyleSample", async () => {
  const { memo } = await import("react");
  return {
    ColorStyleSample: memo(({ words, marked }: { words?: string[]; marked?: number[] }) => {
      const key = words?.join(" ") ?? "style";
      samples.set(key, (samples.get(key) ?? 0) + 1);
      return <span data-testid="sample">{marked?.join(",")}</span>;
    }),
  };
});

// renders per button name: the chips hold one each
const buttons = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/Button", async (original) => {
  const real = await original<typeof import("@/components/Button")>();
  return {
    ...real,
    Button: (props: import("@/components/Button").ButtonProps) => {
      const name = props["aria-label"] ?? "";
      buttons.set(name, (buttons.get(name) ?? 0) + 1);
      return <real.Button {...props} />;
    },
  };
});

const rule: ColorRule = {
  id: 7,
  styleId: 1,
  sortOrder: 0,
  wordClasses: ["place"],
  keys: [],
  excludedKeys: [],
  groupIds: [],
  hitCount: 3,
  exceptionCount: 0,
};
const layer = (bulkTags: ColorRule[]): ColorLayer => ({
  id: 3,
  name: "Meine Ebene",
  mine: true,
  imported: false,
  hidden: false,
  spanCount: 0,
  bulkTagCount: bulkTags.length,
  styles: [
    {
      id: 1,
      name: "Alpha",
      sortOrder: 0,
      background: "grey",
      quotesDouble: false,
      bold: false,
      italic: false,
      spanCount: 0,
      bulkTagCount: bulkTags.length,
    },
  ],
  bulkTags,
});
const hit = (verse: number, excluded = false): ColorHit => ({
  lxxRefId: verse,
  position: 1,
  occurrence: 0,
  bibleBookId: 1,
  chapter: 16,
  verse,
  strongs: "H1",
  original: `wort${verse}`,
  excluded,
  words: [
    { position: 1, text: "Vers" },
    { position: 2, text: String(verse) },
  ],
  hits: [2],
});
// new objects for every answer, as the server sends them
const preview = (): ColorRulePreview => ({
  oldTestament: { sourceWords: 3, germanWords: 3 },
  newTestament: { sourceWords: 0, germanWords: 0 },
  keys: [{ strongs: "H1", sourceWords: 3, germanWords: 3 }],
  page: 1,
  pageSize: 20,
  total: 3,
  occurrences: [hit(1), hit(2), hit(3)],
});

function show(bulkTags: ColorRule[], handlers: Record<string, () => Response> = {}) {
  const mock = stubApi({
    "GET /auth/me": () => json(me),
    "GET /colorLayers/3": () => json(layer(bulkTags)),
    "GET /bible/structure": () => json([]),
    "POST /colorLayers/bulkTags/preview": () => json(preview()),
    ...handlers,
  });
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <ToastProvider>
        <MemoryRouter initialEntries={["/color-layers/3"]}>
          <AuthProvider>
            <Routes>
              <Route path="/color-layers/:id" element={<ColorLayerPage />} />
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

const button = (name: string | RegExp) => screen.getByRole("button", { name });
const colorSwitch = (verse: number) =>
  screen.getByRole("switch", { name: new RegExp(`wort${verse} färben`) });

async function openTab(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole("tab", { name: "Regeln" }));
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
  samples.clear();
});
afterEach(() => vi.unstubAllGlobals());

describe("colour layers: rules", () => {
  it("previews a new rule and saves it with the switched-off occurrence", async () => {
    const user = userEvent.setup();
    const sent = show([], { "POST /colorLayers/3/bulkTags": () => json(layer([rule]), 201) });
    await openTab(user);
    await user.click(button("Neue Regel"));
    await user.click(button("Speichern"));
    expect(screen.getByRole("alert")).toHaveTextContent("Wortklasse");
    await user.click(screen.getByRole("switch", { name: "Ortsnamen" }));
    expect(await screen.findByText(/Kein Treffer im Neuen Testament/)).toBeVisible();
    await user.click(colorSwitch(2));
    expect(colorSwitch(2)).not.toBeChecked();
    await user.selectOptions(screen.getByRole("combobox", { name: /Stil/ }), "1");
    // above and below the hits
    const [top, bottom] = screen.getAllByRole("button", { name: "Speichern" });
    expect(bottom).toBeDefined();
    expect(screen.getAllByRole("button", { name: "Abbrechen" })).toHaveLength(2);
    if (top) await user.click(top);
    await waitFor(() => {
      const create = sent("POST").find((call) => call.url === "/colorLayers/3/bulkTags");
      expect(create?.body).toEqual({
        wordClasses: ["place"],
        keys: [],
        excludedKeys: [],
        groupIds: [],
        styleId: 1,
        exceptions: [{ lxxRefId: 2, position: 1, occurrence: 0 }],
      });
    });
    expect(sent("PUT")).toHaveLength(0);
  });

  it("turns the numbers of a rule into a word group, for maintainers", async () => {
    const user = userEvent.setup();
    const group = { id: 7, name: "Flüche", keyCount: 1, ruleCount: 0, keys: ["H1"] };
    let made = false;
    const sent = show([{ ...rule, wordClasses: [], keys: ["H1"] }], {
      "GET /auth/me": () => json({ ...me, roles: ["Maintainer"] }),
      "GET /colorGroups": () => json({ groups: made ? [group] : [] }),
      "POST /colorGroups": () => {
        made = true;
        return json(group, 201);
      },
      "GET /bible/strongs/H1": () => json({ strongs: "H1", lemma: "אָב" }),
    });
    await openTab(user);
    await user.click(await screen.findByRole("button", { name: /bearbeiten/ }));
    await user.click(await screen.findByRole("button", { name: "Als Gruppe speichern" }));
    await user.type(screen.getByRole("textbox", { name: "Name" }), "Flüche");
    await user.click(button("Gruppe anlegen"));

    expect(
      await screen.findByRole("button", { name: /Wortgruppe Flüche entfernen/ }),
    ).toBeVisible();
    expect(sent("POST").find((call) => call.url === "/colorGroups")?.body).toEqual({
      name: "Flüche",
      keys: ["H1"],
    });
  });

  it("adds a word group to a rule and renders only the new chip (render count)", async () => {
    const user = userEvent.setup();
    const groups = [
      { id: 7, name: "Flüche", keyCount: 1, ruleCount: 1 },
      { id: 8, name: "Tugenden", keyCount: 1, ruleCount: 0 },
    ];
    const old = { ...rule, wordClasses: [], keys: ["H1"], groupIds: [7] };
    const sent = show([old], {
      "GET /colorGroups": () => json({ groups }),
      "GET /bible/strongs/H1": () => json({ strongs: "H1", lemma: "אָב" }),
      "PUT /colorLayers/3/bulkTags/7": () => json(layer([{ ...old, groupIds: [7, 8] }])),
    });
    await openTab(user);
    await user.click(await screen.findByRole("button", { name: /^Regel Flüche.* bearbeiten$/ }));
    await screen.findByRole("switch", { name: /wort1 färben/ });
    buttons.clear();
    await user.selectOptions(screen.getByRole("combobox", { name: /^Wortgruppe/ }), "8");
    expect(button("Wortgruppe Tugenden entfernen")).toBeVisible();
    expect(buttons.get("Wortgruppe Flüche entfernen")).toBeUndefined();
    expect(buttons.get("H1 entfernen")).toBeUndefined();

    await waitFor(() =>
      expect(sent("POST").some((call) => call.body.groupIds?.length === 2)).toBe(true),
    );
    await user.click(screen.getAllByRole("button", { name: "Speichern" })[0] as HTMLElement);
    await waitFor(() => expect(sent("PUT")[0]?.body.groupIds).toEqual([7, 8]));
  });

  it("stores an exception of a saved rule at once and renders only its row (render count)", async () => {
    const user = userEvent.setup();
    const sent = show([rule], {
      "PUT /colorLayers/3/bulkTags/7/exceptions": () =>
        json(layer([{ ...rule, exceptionCount: 1 }])),
    });
    await openTab(user);
    await user.click(await screen.findByRole("button", { name: "Regel Ortsnamen bearbeiten" }));
    await screen.findByRole("switch", { name: /wort1 färben/ });
    samples.clear();
    await user.click(colorSwitch(2));
    await waitFor(() => expect(sent("PUT")).toHaveLength(1));
    expect(sent("PUT")[0]?.body).toEqual({ lxxRefId: 2, position: 1, occurrence: 0 });
    // the preview is asked again and answers with new objects
    await waitFor(() => expect(sent("POST").length).toBeGreaterThan(1));
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect([...samples.entries()].filter(([key]) => key !== "style")).toEqual([["Vers 2", 1]]);
  });

  it("deletes a rule and brings it back with its exceptions", async () => {
    const user = userEvent.setup();
    const sent = show([{ ...rule, exceptionCount: 1 }], {
      "POST /colorLayers/bulkTags/preview": () =>
        json({ ...preview(), total: 1, occurrences: [hit(2, true)] }),
      "DELETE /colorLayers/3/bulkTags/7": () => json(layer([])),
      "POST /colorLayers/3/bulkTags": () => json(layer([rule]), 201),
    });
    await openTab(user);
    await user.click(await screen.findByRole("button", { name: "Regel Ortsnamen löschen" }));
    await user.click(await screen.findByRole("button", { name: "Rückgängig" }));
    await waitFor(() => {
      const create = sent("POST").find((call) => call.url === "/colorLayers/3/bulkTags");
      expect(create?.body.exceptions).toEqual([{ lxxRefId: 2, position: 1, occurrence: 0 }]);
    });
  });
});
