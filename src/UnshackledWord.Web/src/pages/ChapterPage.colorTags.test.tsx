import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type * as ButtonModule from "@/components/Button";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { setSpeakerSetting } from "@/lib/bible/speakerSetting";
import { setActiveColorLayer } from "@/lib/colorLayers/choice";
import { fixtureBooks, fixtureChapterWords } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";

/** Renders per word; each word renders exactly one Button. */
const wordRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/Button", async (original) => {
  const actual = await original<typeof ButtonModule>();
  return {
    ...actual,
    Button: (props: ButtonModule.ButtonProps & { "data-word-key"?: string }) => {
      const key = props["data-word-key"];
      if (key) wordRenders.set(key, (wordRenders.get(key) ?? 0) + 1);
      return actual.Button(props);
    },
  };
});

const john = {
  id: 43,
  testament: "nt",
  nameDe: "Johannes",
  nameEn: "John",
  abbreviationDe: "Joh",
  abbreviationEn: "John",
  versesPerChapter: Array<number>(21).fill(20),
};

const style = { quotesDouble: false, bold: false, italic: false, spanCount: 1, bulkTagCount: 0 };
const layer = {
  id: 1,
  name: "Verheißungen",
  mine: false,
  imported: false,
  hidden: false,
  spanCount: 2,
  bulkTagCount: 0,
  styles: [
    { ...style, id: 1, name: "Zusage", sortOrder: 1, background: "pink" },
    { ...style, id: 2, name: "Name", sortOrder: 2, underline: "green", bold: true },
    { ...style, id: 3, name: "Unbenutzt", sortOrder: 3, box: "blue" },
  ],
};
/** Words 2–3 of verse 2 (b6, b7) and, bold, word 1 of verse 3 (b9). */
const tags = [
  { id: "s1", styleId: 1, german: [{ verse: 2, from: 2, to: 3 }], original: [] },
  { id: "b4", styleId: 2, german: [{ verse: 3, from: 1, to: 1 }], original: [] },
];

function stubFetch(chapter: () => Response = () => json({ layerId: 1, updatedAt: "", tags })) {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.includes("/meta-bible/structure")) return json({ books: [...fixtureBooks, john] });
      if (url.includes("/auth/me")) return new Response("", { status: 401 });
      if (url.includes("/colorLayers/1/chapter/43/3?level=200")) return chapter();
      if (url.endsWith("/colorLayers")) return json({ layers: [layer] });
      if (url.includes("chapterWords")) return json(fixtureChapterWords);
      return new Response("{}", { status: 404 });
    }),
  );
}
const json = (body: unknown) => new Response(JSON.stringify(body));

async function openChapter() {
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: ["/bible/43/3"] },
  );
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <AuthProvider>
        <ToastProvider>
          <RouterProvider router={router} />
        </ToastProvider>
      </AuthProvider>
    </QueryClientProvider>,
  );
  await screen.findByText("Dieser");
}

const word = (id: number) => document.querySelector(`[data-word-key="b${id}"]`);
const surfaces = () => document.querySelectorAll(".verse-main > svg");
const changedSince = (before: Map<string, number>) =>
  [...wordRenders.keys()].filter((k) => wordRenders.get(k) !== before.get(k)).sort();

beforeEach(async () => {
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  localStorage.clear();
  await i18n.changeLanguage("de");
});
afterEach(() => {
  cleanup();
  act(() => {
    setActiveColorLayer(undefined);
    setSpeakerSetting("off");
  });
  wordRenders.clear();
  vi.unstubAllGlobals();
});

describe("ChapterPage colour layer", () => {
  it("renders only bold and italic words on switching (render count)", async () => {
    stubFetch();
    await openChapter();
    let before = new Map(wordRenders);
    act(() => setActiveColorLayer(1));
    await waitFor(() => expect(surfaces()).toHaveLength(2));
    expect(changedSince(before)).toEqual(["b9"]);
    expect(word(9)).toHaveClass("tag-bold");
    expect(word(6)?.closest(".verse-main")).toHaveAttribute("data-theme", "light");

    before = new Map(wordRenders);
    act(() => setActiveColorLayer(undefined));
    expect(changedSince(before)).toEqual(["b9"]);
    expect(surfaces()).toHaveLength(0);
    expect(document.querySelector('[data-theme="light"]')).toBeNull();
  });

  it("lists the styles of the chapter with their meanings", async () => {
    stubFetch();
    setActiveColorLayer(1);
    await openChapter();
    const legend = within(screen.getByRole("region", { name: "Legende" }));
    await legend.findByText("Zusage");
    expect(legend.getByText("Verheißungen")).toBeVisible();
    expect(legend.getByText("Name")).toBeVisible();
    expect(legend.queryByText("Unbenutzt")).not.toBeInTheDocument();
  });

  it("names the tags of a word in its detail", async () => {
    stubFetch();
    setActiveColorLayer(1);
    await openChapter();
    await waitFor(() => expect(surfaces()).toHaveLength(2));
    await userEvent.click(word(9) as HTMLElement);
    const detail = within(await screen.findByRole("dialog"));
    expect(detail.getByText("Farbe:")).toBeInTheDocument();
    expect(detail.getByText("alle Vorkommen")).toBeInTheDocument();
  });

  it("is switched off by choosing speakers", async () => {
    stubFetch();
    setActiveColorLayer(1);
    await openChapter();
    await userEvent.click(screen.getByRole("button", { name: "Ansicht" }));
    expect(screen.getByRole("menuitemradio", { name: "Farbebene" })).toHaveAttribute(
      "aria-checked",
      "true",
    );
    await userEvent.click(screen.getByRole("menuitemradio", { name: "Alle Sprecher" }));
    expect(localStorage.getItem("uw.reader.colorLayer")).toBeNull();
    expect(screen.queryByRole("region", { name: "Legende" })).not.toBeInTheDocument();
  });

  it("switches a layer off that is gone, and says so", async () => {
    stubFetch(() => new Response("{}", { status: 404 }));
    setActiveColorLayer(1);
    await openChapter();
    await screen.findByText("Die Farbebene gibt es nicht (mehr). Die Farben sind aus.");
    expect(localStorage.getItem("uw.reader.colorLayer")).toBeNull();
  });
});

describe("ChapterPage tagging in the reader", () => {
  const writes: { method: string; url: string; body?: unknown }[] = [];
  function stubSignedIn(refusal?: string, after: () => unknown = () => tags) {
    writes.length = 0;
    vi.stubGlobal(
      "fetch",
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input);
        const method = init?.method ?? "GET";
        if (url.includes("/meta-bible/structure")) return json({ books: [...fixtureBooks, john] });
        if (url.includes("/auth/me"))
          return json({ userId: 1, email: "a@b.c", displayName: "Ada" });
        if (url.includes("/bulkTags/4/word"))
          return json({ occurrences: [{ lxxRefId: 43003003, position: 1, occurrence: 0 }] });
        if (url.includes("/exceptions")) {
          writes.push({ method, url, body: init?.body && JSON.parse(String(init.body)) });
          return json({ ...layer, mine: true });
        }
        if (url.includes("/spans")) {
          writes.push({ method, url, body: init?.body && JSON.parse(String(init.body)) });
          return refusal
            ? new Response(JSON.stringify({ errors: { verses: [refusal] } }), { status: 400 })
            : json({ layerId: 1, updatedAt: "", tags: after() });
        }
        if (url.includes("/colorLayers/1/chapter/43/3"))
          return json({ layerId: 1, updatedAt: "", tags });
        if (url.endsWith("/colorLayers")) return json({ layers: [{ ...layer, mine: true }] });
        if (url.includes("chapterWords")) return json(fixtureChapterWords);
        return new Response("{}", { status: 404 });
      }),
    );
  }

  async function select() {
    const user = userEvent.setup();
    await user.click(word(5) as HTMLElement);
    await user.keyboard("{Shift>}");
    await user.click(word(6) as HTMLElement);
    await user.keyboard("{/Shift}");
    return user;
  }

  it("tags the selected words with a style; the popup renders no word", async () => {
    stubSignedIn();
    setActiveColorLayer(1);
    await openChapter();
    await waitFor(() => expect(surfaces()).toHaveLength(2));
    const user = await select();
    const trigger = await screen.findByRole("button", { name: "Farbe" });
    // leaving the word renders it: not part of the popup
    await user.hover(trigger);
    const before = new Map(wordRenders);
    await user.click(trigger);
    expect(changedSince(before)).toEqual([]);
    await user.click(screen.getByRole("button", { name: /Zusage/ }));
    await waitFor(() => expect(writes).toHaveLength(1));
    expect(writes[0]).toMatchObject({
      method: "POST",
      body: {
        styleId: 1,
        bibleBookId: 43,
        chapter: 3,
        level: 200,
        verses: [{ verse: 2, positions: [1, 2] }],
      },
    });
    await waitFor(() =>
      expect(screen.queryByRole("button", { name: "Farbe" })).not.toBeInTheDocument(),
    );
  });

  it("shows a refusal in the language of the reader", async () => {
    stubSignedIn("These words have no counterpart in the original text.");
    setActiveColorLayer(1);
    await openChapter();
    const user = await select();
    await user.click(await screen.findByRole("button", { name: "Farbe" }));
    await user.click(await screen.findByRole("button", { name: /Zusage/ }));
    await screen.findByText("Diese Wörter haben keine Entsprechung im Grundtext.");
  });

  it("offers the own layers when none is on", async () => {
    stubSignedIn();
    await openChapter();
    const user = await select();
    await user.click(await screen.findByRole("button", { name: "Farbe" }));
    expect(screen.getByRole("button", { name: "Neue Ebene …" })).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Verheißungen" }));
    expect(localStorage.getItem("uw.reader.colorLayer")).toBe("1");
    expect(await screen.findByRole("button", { name: "Neuer Stil …" })).toBeVisible();
  });

  it("removes a tag from the word detail and brings it back", async () => {
    stubSignedIn();
    setActiveColorLayer(1);
    await openChapter();
    await waitFor(() => expect(surfaces()).toHaveLength(2));
    await userEvent.click(word(6) as HTMLElement);
    const detail = within(await screen.findByRole("dialog"));
    await userEvent.click(await detail.findByRole("button", { name: "Entfernen" }));
    await userEvent.click(await screen.findByRole("button", { name: "Rückgängig" }));
    await waitFor(() => expect(writes).toHaveLength(2));
    expect(writes[0]).toMatchObject({ method: "DELETE" });
    expect(writes[1]).toMatchObject({
      method: "POST",
      body: { styleId: 1, verses: [{ verse: 2, positions: [2, 3] }] },
    });
  });

  it("leaves one occurrence out of a rule and takes it back", async () => {
    stubSignedIn();
    setActiveColorLayer(1);
    await openChapter();
    await waitFor(() => expect(surfaces()).toHaveLength(2));
    await userEvent.click(word(9) as HTMLElement);
    const detail = within(await screen.findByRole("dialog"));
    await userEvent.click(await detail.findByRole("button", { name: "Nur hier nicht" }));
    await userEvent.click(await screen.findByRole("button", { name: "Rückgängig" }));
    await waitFor(() => expect(writes).toHaveLength(2));
    expect(writes[0]).toMatchObject({
      method: "PUT",
      body: { lxxRefId: 43003003, position: 1, occurrence: 0 },
    });
    expect(writes[1]?.method).toBe("DELETE");
  });

  it("selecting renders no other word; a new tag renders only the verse it touches (render count)", async () => {
    const bold = { id: "s9", styleId: 2, german: [{ verse: 2, from: 3, to: 3 }], original: [] };
    let answered: unknown[] = tags;
    stubSignedIn(undefined, () => {
      answered = [...tags, bold];
      return answered;
    });
    setActiveColorLayer(1);
    await openChapter();
    await waitFor(() => expect(surfaces().length).toBeGreaterThan(0));
    const user = userEvent.setup();
    await user.click(word(7) as HTMLElement);
    await user.keyboard("{Escape}");
    let before = new Map(wordRenders);
    await user.keyboard("{Shift>}");
    await user.click(word(7) as HTMLElement);
    await user.keyboard("{/Shift}");
    expect(changedSince(before)).toEqual(["b7"]);
    const trigger = await screen.findByRole("button", { name: "Farbe" });
    await user.click(trigger);
    before = new Map(wordRenders);
    await user.click(screen.getByRole("button", { name: /Name/ }));
    await waitFor(() => expect(writes).toHaveLength(1));
    await waitFor(() => expect(trigger).not.toBeInTheDocument());
    expect(changedSince(before)).toEqual(["b7"]);
  });

  it("tags a phrase over two verses", async () => {
    stubSignedIn();
    setActiveColorLayer(1);
    await openChapter();
    const user = userEvent.setup();
    await user.click(word(6) as HTMLElement);
    await user.keyboard("{Escape}{Shift>}");
    await user.click(word(9) as HTMLElement);
    await user.keyboard("{/Shift}");
    await user.click(await screen.findByRole("button", { name: "Farbe" }));
    await user.click(await screen.findByRole("button", { name: /Zusage/ }));
    await waitFor(() => expect(writes).toHaveLength(1));
    expect(writes[0]?.body).toMatchObject({
      verses: [
        { verse: 2, positions: [2, 3, 4] },
        { verse: 3, positions: [1] },
      ],
    });
  });

  it("tags by long press and tap on touch", async () => {
    stubSignedIn();
    setActiveColorLayer(1);
    await openChapter();
    fireEvent.pointerDown(word(5) as HTMLElement, { pointerType: "touch", pointerId: 1 });
    await screen.findByRole("button", { name: "Farbe" }, { timeout: 2000 });
    fireEvent.pointerUp(word(5) as HTMLElement, { pointerType: "touch", pointerId: 1 });
    await userEvent.click(word(6) as HTMLElement);
    await userEvent.click(screen.getByRole("button", { name: "Farbe" }));
    await userEvent.click(await screen.findByRole("button", { name: /Zusage/ }));
    await waitFor(() => expect(writes).toHaveLength(1));
    expect(writes[0]?.body).toMatchObject({ verses: [{ verse: 2, positions: [1, 2] }] });
  });

  it("marks first and last word with Shift+Enter; the popup takes the focus and gives it back", async () => {
    stubSignedIn();
    setActiveColorLayer(1);
    await openChapter();
    const user = userEvent.setup();
    const press = async (id: number) => {
      act(() => (word(id) as HTMLElement).focus());
      await user.keyboard("{Shift>}{Enter}{/Shift}");
    };
    await press(5);
    expect(document.activeElement).toBe(word(5));
    await press(6);
    const popup = document.querySelector("[data-note-selection]") as HTMLElement;
    expect(popup).toContainElement(document.activeElement as HTMLElement);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    await user.keyboard("{Escape}");
    expect(popup).not.toBeInTheDocument();
    expect(document.activeElement).toBe(word(6));
  });
});
