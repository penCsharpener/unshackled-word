import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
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
