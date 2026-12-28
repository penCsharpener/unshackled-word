import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { ColorLayer, ColorStyle } from "@/lib/colorLayers/types";
import { json, me, stubApi } from "@/test/authHelpers";
import { ColorLayerPage } from "./ColorLayerPage";
import { ColorLayersPage } from "./ColorLayersPage";

// one count per style row (its sample gets the style itself) and one for the sample of the form
const samples = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/ColorStyleSample", async () => {
  const { memo } = await import("react");
  return {
    ColorStyleSample: memo(
      ({ marks, variant, text }: { marks: { name?: string }; variant?: string; text?: string }) => {
        const key = variant === "lines" ? "form" : (text ?? marks.name ?? "?");
        samples.set(key, (samples.get(key) ?? 0) + 1);
        return <span data-testid="sample">{text}</span>;
      },
    ),
  };
});

const style = (id: number, name: string, over: Partial<ColorStyle> = {}): ColorStyle => ({
  id,
  name,
  sortOrder: id,
  background: "pink",
  underline: "green",
  quotesDouble: false,
  bold: false,
  italic: false,
  spanCount: 0,
  bulkTagCount: 0,
  ...over,
});
const layer = (over: Partial<ColorLayer> = {}): ColorLayer => ({
  id: 3,
  name: "Meine Ebene",
  mine: true,
  imported: false,
  hidden: false,
  spanCount: 5,
  bulkTagCount: 2,
  styles: [style(1, "Alpha"), style(2, "Beta", { spanCount: 5, bulkTagCount: 2, box: "blue" })],
  ...over,
});

function show(route: string, handlers: Record<string, () => Response>, signedIn = true) {
  const mock = stubApi({
    "GET /auth/me": () => (signedIn ? json(me) : new Response("", { status: 401 })),
    ...handlers,
  });
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <ToastProvider>
        <MemoryRouter initialEntries={[route]}>
          <AuthProvider>
            <Routes>
              <Route path="/color-layers" element={<ColorLayersPage />} />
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

beforeEach(async () => {
  await i18n.changeLanguage("de");
  samples.clear();
});
afterEach(() => vi.unstubAllGlobals());

describe("colour layers: list", () => {
  it("says that there is none and creates one only with a name and CC0", async () => {
    const user = userEvent.setup();
    const sent = show("/color-layers", {
      "GET /colorLayers": () => json({ layers: [] }),
      "POST /colorLayers": () => json(layer({ styles: [] }), 201),
      "GET /colorLayers/3": () => json(layer({ styles: [] })),
    });
    expect(await screen.findByText(/Noch keine Farbebenen/)).toBeVisible();
    await user.click(button("Neue Ebene"));
    await user.click(button("Anlegen"));
    expect(screen.getByRole("alert")).toHaveTextContent("Namen");
    await user.type(screen.getByRole("textbox", { name: "Name" }), " Meine Ebene ");
    await user.click(button("Anlegen"));
    expect(screen.getByRole("alert")).toHaveTextContent("CC0");
    expect(sent("POST")).toHaveLength(0);
    await user.click(screen.getByRole("checkbox"));
    await user.click(button("Anlegen"));
    expect(await screen.findByText(/Noch keine Stile/)).toBeVisible();
    expect(sent("POST")).toEqual([
      { url: "/colorLayers", body: { name: "Meine Ebene", cc0: true } },
    ]);
  });

  it("offers a signed-out reader no new layer", async () => {
    show("/color-layers", { "GET /colorLayers": () => json({ layers: [] }) }, false);
    expect(await screen.findByText(/Melde dich an/)).toBeVisible();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("lists the own layers first", async () => {
    const other = layer({ id: 4, name: "Fremde", mine: false, authorName: "Bob" });
    show("/color-layers", { "GET /colorLayers": () => json({ layers: [other, layer()] }) });
    const names = (await screen.findAllByRole("heading", { level: 2 })).map((h) => h.textContent);
    expect(names).toEqual(["Meine Ebene", "Fremde"]);
    expect(screen.getByRole("link", { name: "Bearbeiten: Meine Ebene" })).toBeVisible();
    expect(screen.getByRole("link", { name: "Ansehen: Fremde" })).toBeVisible();
    expect(screen.getByText(/Von Bob/)).toBeVisible();
  });
});

describe("colour layers: styles", () => {
  const open = (over: Partial<ColorLayer> = {}, handlers: Record<string, () => Response> = {}) =>
    show("/color-layers/3", { "GET /colorLayers/3": () => json(layer(over)), ...handlers });

  it("shows somebody else's layer without controls", async () => {
    open({ mine: false });
    expect(await screen.findByText("Alpha")).toBeVisible();
    // only the reader's own switch, nothing that writes
    expect(screen.getAllByRole("button")).toEqual([
      screen.getByRole("button", { name: /^Aktivieren/ }),
    ]);
  });

  it("switches a layer on for the reader, and speaker colours off", async () => {
    const user = userEvent.setup();
    localStorage.setItem("uw.reader.speakers", "all");
    open({ mine: false });
    await user.click(await screen.findByRole("button", { name: /^Aktivieren/ }));
    expect(localStorage.getItem("uw.reader.colorLayer")).toBe("3");
    expect(localStorage.getItem("uw.reader.speakers")).toBe("off");
    expect(screen.getByText("✓ aktiv")).toBeVisible();
  });

  it("creates a style from marks and colours", async () => {
    const user = userEvent.setup();
    const sent = open({}, { "POST /colorLayers/3/styles": () => json(layer(), 201) });
    await user.click(await screen.findByRole("button", { name: "Neuer Stil" }));
    const form = screen.getByRole("form", { name: "Neuer Stil" });
    await user.type(within(form).getByRole("textbox"), "Verheißung");
    await user.click(within(form).getByRole("button", { name: "Speichern" }));
    expect(within(form).getByRole("alert")).toHaveTextContent("mindestens ein Zeichen");
    await user.click(within(form).getByRole("switch", { name: "Hintergrund" }));
    await user.click(within(form).getByRole("radio", { name: "Rosa" }));
    await user.click(within(form).getByRole("switch", { name: "Unterstrichen" }));
    const line = within(form).getByRole("radiogroup", { name: "Unterstrichen" });
    // the colour chosen last, then by keyboard to the one before it
    expect(within(line).getByRole("radio", { name: "Rosa" })).toBeChecked();
    within(line).getByRole("radio", { name: "Rosa" }).focus();
    await user.keyboard("{ArrowLeft}");
    expect(within(line).getByRole("radio", { name: "Rot" })).toHaveFocus();
    await user.click(within(line).getByRole("radio", { name: "Grün" }));
    expect(within(form).getByRole("status")).toHaveTextContent("Sieht genauso aus wie „Alpha“");
    await user.click(within(form).getByRole("button", { name: "Speichern" }));
    await waitFor(() => expect(screen.queryByRole("form")).toBeNull());
    expect(sent("POST")[0]?.body).toEqual({
      name: "Verheißung",
      background: "pink",
      underline: "green",
      quotesDouble: false,
      bold: false,
      italic: false,
    });
  });

  it("renders no style of the list while typing and choosing colours", async () => {
    const user = userEvent.setup();
    open();
    await user.click(await screen.findByRole("button", { name: "Alpha bearbeiten" }));
    const list = samples.get("Beta");
    const form = samples.get("form") as number;
    await user.type(screen.getByRole("textbox"), "xyz");
    expect(samples.get("form")).toBe(form);
    await user.click(screen.getAllByRole("radio", { name: "Blau" })[0] as HTMLElement);
    expect(samples.get("form")).toBe(form + 1);
    expect(samples.get("Beta")).toBe(list);
  });

  it("moves a style by swapping two numbers", async () => {
    const user = userEvent.setup();
    const sent = open(
      {},
      {
        "PUT /colorLayers/3/styles/1": () => json(layer()),
        "PUT /colorLayers/3/styles/2": () => json(layer()),
      },
    );
    expect(await screen.findByRole("button", { name: "Alpha nach oben" })).toBeDisabled();
    await user.click(button("Beta nach oben"));
    await waitFor(() => expect(sent("PUT")).toHaveLength(2));
    expect(sent("PUT").map(({ url, body }) => [url, body.name, body.sortOrder])).toEqual([
      ["/colorLayers/3/styles/2", "Beta", 1],
      ["/colorLayers/3/styles/1", "Alpha", 2],
    ]);
  });

  it("deletes an unused style at once and brings it back", async () => {
    const user = userEvent.setup();
    const sent = open(
      {},
      {
        "DELETE /colorLayers/3/styles/1": () => new Response(null, { status: 204 }),
        "POST /colorLayers/3/styles": () => json(layer(), 201),
      },
    );
    await user.click(await screen.findByRole("button", { name: "Alpha löschen" }));
    await user.click(await screen.findByRole("button", { name: "Rückgängig" }));
    await waitFor(() => expect(sent("POST")).toHaveLength(1));
    expect(sent("DELETE")[0]?.url).toBe("/colorLayers/3/styles/1");
    expect(sent("POST")[0]?.body).toMatchObject({
      name: "Alpha",
      sortOrder: 1,
      underline: "green",
    });
  });

  it("asks what becomes of the tags of a used style", async () => {
    const user = userEvent.setup();
    const sent = open(
      {},
      {
        "DELETE /colorLayers/3/styles/2?moveTo=1": () => new Response(null, { status: 204 }),
      },
    );
    await user.click(await screen.findByRole("button", { name: "Beta löschen" }));
    const dialog = screen.getByRole("dialog");
    expect(dialog).toHaveTextContent("2 Regeln, 5 Markierungen");
    expect(sent("DELETE")).toHaveLength(0);
    await user.click(within(dialog).getByRole("button", { name: "Umstellen und Stil löschen" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(sent("DELETE")[0]?.url).toBe("/colorLayers/3/styles/2?moveTo=1");
  });

  it("asks too when the style was used meanwhile", async () => {
    const user = userEvent.setup();
    open(
      {},
      {
        "DELETE /colorLayers/3/styles/1": () => json({ spanCount: 1, bulkTagCount: 0 }, 409),
      },
    );
    await user.click(await screen.findByRole("button", { name: "Alpha löschen" }));
    expect(await screen.findByRole("dialog")).toHaveTextContent("1 Markierung.");
  });

  it("names what is deleted with a layer", async () => {
    const user = userEvent.setup();
    open();
    await user.click(await screen.findByRole("button", { name: "Ebene löschen" }));
    expect(screen.getByRole("dialog")).toHaveTextContent("2 Stile, 2 Regeln und 5 Markierungen");
  });
});

describe("colour layers: tags", () => {
  const john = {
    id: 43,
    testament: "nt",
    nameDe: "Johannes",
    nameEn: "John",
    abbreviationDe: "Joh",
    abbreviationEn: "John",
    versesPerChapter: Array<number>(21).fill(51),
  };
  const item = (spanId: number, text: string, over = {}) => ({
    spanId,
    styleId: 1,
    bibleBookId: 43,
    chapter: 14,
    german: [{ verse: 9, from: 1, to: 2 }],
    text,
    stale: false,
    ...over,
  });
  const spans = (items: ReturnType<typeof item>[], over = {}) => ({
    total: items.length,
    page: 1,
    pageSize: 50,
    items,
    staleSpans: 0,
    staleExceptions: 0,
    stale: [],
    ...over,
  });
  const chapter = () => json({ layerId: 3, updatedAt: "", tags: [] });

  async function openTags(answer: () => unknown, mine = true) {
    const calls = show("/color-layers/3", {
      "GET /colorLayers/3": () => json(layer({ mine })),
      "GET /meta-bible/structure": () => json({ books: [john] }),
      "GET /colorLayers/3/spans?page=1&level=200": () => json(answer()),
      "PUT /colorLayers/3/spans/11": chapter,
      "DELETE /colorLayers/3/spans/11?level=200": chapter,
      "POST /colorLayers/3/spans": chapter,
    });
    await userEvent.click(await screen.findByRole("tab", { name: "Markierungen" }));
    return calls;
  }

  it("lists reference, words and link by book; somebody else's layer has no controls", async () => {
    await openTags(() => spans([item(11, "Wer mich sieht")]), false);
    expect(await screen.findByRole("link", { name: "Johannes 14,9" })).toHaveAttribute(
      "href",
      "/bible/43/14#v9",
    );
    expect(screen.getByRole("heading", { name: "Johannes" })).toBeVisible();
    expect(screen.getByText("Wer mich sieht")).toBeVisible();
    expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /entfernen/ })).not.toBeInTheDocument();
  });

  it("says which tags and exceptions no longer match", async () => {
    await openTags(() =>
      spans([item(11, "", { stale: true, german: [] })], {
        staleSpans: 1,
        staleExceptions: 2,
        stale: [{ spanId: 11, bibleBookId: 43, chapter: 14, verse: 9 }],
      }),
    );
    expect(
      await screen.findByText(
        "1 Markierung passt nicht mehr zum Text, 2 Ausnahmen passen nicht mehr zum Text",
      ),
    ).toBeVisible();
    expect(screen.getByText("Passt nicht mehr zum Text.")).toBeVisible();
  });

  it("changes the style and renders only that row again (render count)", async () => {
    let styleId = 1;
    const calls = await openTags(() => spans([item(11, "erste", { styleId }), item(12, "zweite")]));
    const [select] = await screen.findAllByRole("combobox", { name: "Stil für Johannes 14,9" });
    const before = samples.get("zweite");
    styleId = 2;
    await userEvent.selectOptions(select as HTMLElement, "2");
    await waitFor(() => expect(samples.get("erste")).toBeGreaterThan(1));
    expect(calls("PUT")).toEqual([
      { url: "/colorLayers/3/spans/11", body: { styleId: 2, level: 200 } },
    ]);
    expect(samples.get("zweite")).toBe(before);
  });

  it("removes a tag and brings it back", async () => {
    const calls = await openTags(() => spans([item(11, "erste")]));
    await userEvent.click(
      await screen.findByRole("button", { name: "Markierung in Johannes 14,9 entfernen" }),
    );
    await userEvent.click(await screen.findByRole("button", { name: "Rückgängig" }));
    await waitFor(() => expect(calls("POST")).toHaveLength(1));
    expect(calls("DELETE")).toHaveLength(1);
    expect(calls("POST")[0]?.body).toMatchObject({
      styleId: 1,
      bibleBookId: 43,
      chapter: 14,
      verses: [{ verse: 9, positions: [1, 2] }],
    });
  });
});
