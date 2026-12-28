import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { BibleStructureBook } from "@/lib/bible/types";
import { setActiveColorLayer } from "@/lib/colorLayers/choice";
import css from "@/styles/index.css?raw";
import { fixtureBooks, fixtureChapterWords } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";

const john: BibleStructureBook = {
  id: 43,
  testament: "nt",
  nameDe: "Johannes",
  nameEn: "John",
  abbreviationDe: "Joh",
  abbreviationEn: "John",
  versesPerChapter: Array<number>(21).fill(20),
};

async function openChapter(rem: number) {
  vi.stubGlobal("matchMedia", (query: string) => ({
    matches: rem >= Number(/([\d.]+)rem/.exec(query)?.[1] ?? Number.POSITIVE_INFINITY),
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
  const json = (body: unknown) => new Response(JSON.stringify(body));
  const verses = [{ verse: 1, words: [{ id: 901, position: 1, original: "ΑΛΦΑ" }], links: [] }];
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.includes("/meta-bible/structure")) return json({ books: [...fixtureBooks, john] });
      if (url.includes("chapterOriginals")) {
        return json({ bibleBookId: 43, chapter: 3, language: "greek", verses });
      }
      if (url.includes("chapterWords")) return json(fixtureChapterWords);
      if (url.includes("/colorLayers/1/chapter/")) {
        return json({ layerId: 1, updatedAt: "2026-12-28T00:00:00Z", tags: [] });
      }
      if (url.endsWith("/colorLayers")) return json({ layers: [{ id: 1, name: "L", styles: [] }] });
      return new Response("{}", { status: url.includes("/auth/me") ? 401 : 404 });
    }),
  );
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

const light = (selector: string) =>
  document.querySelectorAll(`${selector}[data-theme="light"]`).length;

beforeEach(async () => {
  localStorage.clear();
  setActiveColorLayer(1);
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  await i18n.changeLanguage("de");
});
afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("light surfaces of the reader (0044.2f)", () => {
  it("puts a sheet behind the text and behind a side column that shows tags", async () => {
    await openChapter(120);
    await screen.findByText("ΑΛΦΑ");
    expect(light(".reader-text > .reader-sheet")).toBe(1);
    expect(light('.reader-body > .reader-sheet[data-side="left"]')).toBe(1);
    expect(light(".verse-main")).toBe(document.querySelectorAll(".verse-main").length);
    expect(light('.verse-side[data-mode="original"]')).toBeGreaterThan(0);
    // the rest of the row belongs to the other column
    expect(light(".verse-row")).toBe(0);
    expect(document.querySelector('.reader-head-side [data-theme="light"]')).toBeNull();
  });

  it("lights whole rows without side columns, and Grundtext but not Verweise in the sheet", async () => {
    await openChapter(24);
    expect(light(".verse-row")).toBe(document.querySelectorAll(".verse-row").length);
    const dock = within(screen.getByRole("navigation", { name: "Studienwerkzeuge" }));
    await userEvent.click(dock.getByRole("button", { name: "Grundtext" }));
    await waitFor(() => expect(light(".study-sheet .study-sheet-light")).toBe(1));
    const sheet = within(screen.getByRole("dialog", { name: "Werkzeuge" }));
    await userEvent.click(sheet.getByRole("tab", { name: "Verweise" }));
    await waitFor(() => expect(light(".study-sheet *")).toBe(0));
  });

  it("changes nothing while it is off", async () => {
    setActiveColorLayer(undefined);
    await openChapter(120);
    expect(light("body *")).toBe(0);
    expect(document.querySelector(".reader-sheet")).toBeNull();
  });
});

describe("index.css", () => {
  it("reads --color-* nowhere outside @theme: they would stay dark in a light surface", () => {
    const start = css.indexOf("@theme inline {");
    const outside = css.slice(0, start) + css.slice(css.indexOf("\n}", start));
    expect(outside).not.toContain("var(--color-");
  });

  it("keeps sizes out of the light block", () => {
    const start = css.indexOf('\n[data-theme="light"] {\n  color-scheme');
    expect(start).toBeGreaterThan(0);
    const block = css.slice(start, css.indexOf("\n}", start));
    expect([...block.matchAll(/^ {2}(--[\w-]+)/gm)].every((m) => m[1]?.startsWith("--uw-"))).toBe(
      true,
    );
  });
});
