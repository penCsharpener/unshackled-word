import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { BibleStructureBook } from "@/lib/bible/types";
import css from "@/styles/index.css?raw";
import { fixtureBooks, fixtureChapterWords } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";

/** Renders of the page: `ChapterEndNav` is a plain child of it, so it renders whenever the page does. */
const pageRenders = vi.hoisted(() => ({ count: 0 }));
vi.mock("@/components/ChapterEndNav", () => ({
  ChapterEndNav: () => {
    pageRenders.count += 1;
    return null;
  },
}));

const john: BibleStructureBook = {
  id: 43,
  testament: "nt",
  nameDe: "Johannes",
  nameEn: "John",
  abbreviationDe: "Joh",
  abbreviationEn: "John",
  versesPerChapter: Array<number>(21).fill(20),
};

function stubWidth(rem: number) {
  vi.stubGlobal(
    "matchMedia",
    (query: string) =>
      ({
        matches: rem >= Number(/([\d.]+)rem/.exec(query)?.[1] ?? Number.POSITIVE_INFINITY),
        media: query,
        addEventListener: () => {},
        removeEventListener: () => {},
      }) as unknown as MediaQueryList,
  );
}

async function openChapter(rem: number, path = "/bible/43/3#v2") {
  stubWidth(rem);
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.includes("/meta-bible/structure")) {
        return new Response(JSON.stringify({ books: [...fixtureBooks, john] }));
      }
      if (url.includes("/auth/me")) return new Response("", { status: 401 });
      if (url.includes("chapterWords")) return new Response(JSON.stringify(fixtureChapterWords));
      return new Response("{}", { status: 404 });
    }),
  );
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: [path] },
  );
  render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  await screen.findByText("Dieser");
}

const dock = () => screen.getByRole("navigation", { name: "Studienwerkzeuge" });
const tool = (name: string) => within(dock()).getByRole("button", { name });
const sheet = () => screen.findByRole("dialog", { name: "Werkzeuge" });
const word = (id: number) =>
  document.querySelector<HTMLElement>(`[data-word-key="b${id}"]`) as HTMLElement;

beforeEach(async () => {
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  await i18n.changeLanguage("de");
});
afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
  vi.restoreAllMocks();
});

describe("ChapterPage dock on small screens", () => {
  it("has the chapter arrows and the five tools, each at least 44 px", async () => {
    await openChapter(24);
    const bar = dock();
    expect(within(bar).getByRole("link", { name: /^Voriges Kapitel: / })).toBeInTheDocument();
    expect(within(bar).getByRole("link", { name: /^Nächstes Kapitel: / })).toBeInTheDocument();
    const names = within(bar)
      .getAllByRole("button")
      .map((b) => b.getAttribute("aria-label"));
    expect(names).toEqual(["Verweise", "Grundtext", "Satzbau", "Ähnlich", "Orte"]);
    for (const control of within(bar).getAllByRole("button")) {
      expect(control).toHaveClass("min-h-11", "min-w-11");
    }
    expect(within(bar).getAllByRole("link")).toHaveLength(2);
    expect(within(bar).getAllByRole("link")[0]).toHaveClass("min-h-11", "min-w-11");
  });

  it.each([64, 68.75])("stands with the sheet up to 80rem (%srem)", async (rem) => {
    await openChapter(rem);
    expect(dock()).toHaveClass("study-dock");
    expect(document.querySelector("[data-columns]")).toHaveAttribute("data-columns", "single");
    // the text is centred: no rule moves it aside for the word detail
    expect(css).not.toMatch(/@media \(min-width: 64rem\) \{\s*\.reader-columns/);
  });

  it("is not there from 80rem on", async () => {
    await openChapter(80);
    expect(screen.queryByRole("navigation", { name: "Studienwerkzeuge" })).toBeNull();
  });

  it("leaves no tool switches in the chapter menu", async () => {
    await openChapter(24);
    await userEvent.click(screen.getByRole("button", { name: "Kapitelmenü" }));
    await screen.findByRole("menu");
    expect(screen.queryByRole("menuitemcheckbox", { name: "Grundtext" })).toBeNull();
  });

  it("disables the chapter arrow at the ends of the Bible", async () => {
    await openChapter(24, "/bible/1/1");
    expect(within(dock()).getByRole("button", { name: "Kein voriges Kapitel" })).toBeDisabled();
    expect(within(dock()).getByRole("link", { name: /^Nächstes Kapitel: / })).toBeInTheDocument();
  });

  it("disables the next arrow in the last chapter", async () => {
    await openChapter(24, "/bible/66/22");
    expect(within(dock()).getByRole("button", { name: "Kein nächstes Kapitel" })).toBeDisabled();
  });

  it("opens the sheet on the tab of the tool for the active verse", async () => {
    await openChapter(24);
    await userEvent.click(tool("Verweise"));
    const dialog = await sheet();
    expect(dialog).toHaveAttribute("data-view", "expanded");
    expect(within(dialog).getByRole("heading", { name: "Johannes 3,2" })).toBeInTheDocument();
    expect(within(dialog).getByRole("tab", { name: "Verweise" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(
      within(dialog)
        .getAllByRole("tab")
        .map((t) => t.textContent),
    ).toEqual(["Wort", "Verweise", "Grundtext", "Satzbau", "Ähnlich", "Orte"]);
  });

  it("opens on the tab of another tool and switches tabs", async () => {
    await openChapter(24);
    await userEvent.click(tool("Ähnlich"));
    const dialog = await sheet();
    expect(within(dialog).getByRole("tab", { name: "Ähnlich" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    await userEvent.click(within(dialog).getByRole("tab", { name: "Wort" }));
    expect(within(dialog).getByText(/Tippe ein Wort/)).toBeInTheDocument();
  });

  it("steps to the previous and next verse and stops at the ends", async () => {
    await openChapter(24);
    await userEvent.click(tool("Verweise"));
    const dialog = await sheet();
    await userEvent.click(within(dialog).getByRole("button", { name: "Nächster Vers" }));
    expect(within(dialog).getByRole("heading", { name: "Johannes 3,3" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Nächster Vers" })).toBeDisabled();
    await userEvent.click(within(dialog).getByRole("button", { name: "Voriger Vers" }));
    await userEvent.click(within(dialog).getByRole("button", { name: "Voriger Vers" }));
    expect(within(dialog).getByRole("heading", { name: "Johannes 3,1" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Voriger Vers" })).toBeDisabled();
  });

  it("closes with Escape, with the button and with the grip", async () => {
    await openChapter(24);
    await userEvent.click(tool("Grundtext"));
    await sheet();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();

    await userEvent.click(tool("Grundtext"));
    const dialog = await sheet();
    // the grip is a touch target only, so the sheet has one close button for keyboard and screen readers
    await userEvent.click(within(dialog).getByRole("button", { name: "Schließen" }));
    expect(screen.queryByRole("dialog")).toBeNull();

    await userEvent.click(tool("Grundtext"));
    const grip = (await sheet()).querySelector<HTMLElement>("[data-sheet-grip]");
    expect(grip).toHaveAttribute("aria-hidden", "true");
    expect(grip).toHaveAttribute("tabindex", "-1");
    await userEvent.click(grip as HTMLElement);
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("gives the detail of a word tapped above the sheet, on the tab Wort", async () => {
    await openChapter(24);
    await userEvent.click(tool("Verweise"));
    await sheet();
    await userEvent.click(word(6));
    const dialog = await screen.findByRole("dialog", { name: "Grundtext zu „kam“" });
    expect(dialog).toHaveAttribute("data-view", "expanded");
    expect(within(dialog).getByRole("tab", { name: "Wort" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(within(dialog).getByRole("heading", { name: "Johannes 3,2" })).toBeInTheDocument();
    // the whole sheet closes with one Escape
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("shows the LXX as a tab inside Grundtext in books with a Septuagint only", async () => {
    await openChapter(24, "/bible/19/1");
    await userEvent.click(tool("Grundtext"));
    const dialog = await sheet();
    // five tools tabs and the two of the Grundtext
    expect(within(dialog).getAllByRole("tab")).toHaveLength(8);
    const sub = within(dialog).getByRole("tablist", { name: "Text im Grundtext" });
    expect(
      within(sub)
        .getAllByRole("tab")
        .map((t) => t.textContent),
    ).toEqual(["Grundtext", "LXX"]);
    await userEvent.click(within(sub).getByRole("tab", { name: "LXX" }));
    expect(within(sub).getByRole("tab", { name: "LXX" })).toHaveAttribute("aria-selected", "true");
    // the tab of the sheet stays Grundtext
    expect(
      within(dialog)
        .getAllByRole("tab", { name: "Grundtext" })
        .map((t) => t.getAttribute("aria-selected")),
    ).toEqual(["true", "false"]);
    expect(within(dock()).getAllByRole("button")).toHaveLength(5);
  });

  it("has no LXX tab in the New Testament", async () => {
    await openChapter(24);
    await userEvent.click(tool("Grundtext"));
    const dialog = await sheet();
    expect(within(dialog).queryByRole("tablist", { name: "Text im Grundtext" })).toBeNull();
    expect(within(dialog).queryByRole("tab", { name: "LXX" })).toBeNull();
  });

  it("does not re-render the page for opening, switching and closing the sheet (render count)", async () => {
    await openChapter(24);
    // asking for a tool the first time starts its data: the page follows that once
    for (const name of ["Verweise", "Grundtext", "Satzbau", "Ähnlich"]) {
      await userEvent.click(tool(name));
      await sheet();
      await userEvent.keyboard("{Escape}");
    }
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    await new Promise((resolve) => setTimeout(resolve, 50));
    const before = pageRenders.count;

    await userEvent.click(tool("Ähnlich"));
    const dialog = await sheet();
    await userEvent.click(within(dialog).getByRole("tab", { name: "Verweise" }));
    await userEvent.click(within(dialog).getByRole("tab", { name: "Satzbau" }));
    await userEvent.click(within(dialog).getByRole("button", { name: "Nächster Vers" }));
    await userEvent.click(within(dialog).getByRole("button", { name: "Weniger anzeigen" }));
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(pageRenders.count).toBe(before);
  });
});

describe("keeping clear of the dock and the sheet", () => {
  it("lets the floating button, the toasts and the page end read one token", () => {
    expect(css).toMatch(/:root:has\(\.study-dock\)\s*\{[^}]*--reader-clear-h: var\(--dock-h\)/);
    expect(css).toMatch(/:root:has\(\.study-sheet\)\s*\{[^}]*--reader-clear-h: var\(--sheet-h\)/);
    expect(css).toMatch(/\.reading-fab\s*\{[^}]*bottom: calc\(var\(--reader-clear-h, 0px\)/);
    expect(css).toMatch(
      /:root:has\(\.study-dock\) \.toast-stack,\s*:root:has\(\.study-sheet\) \.toast-stack\s*\{[^}]*var\(--reader-clear-h\)/,
    );
    expect(css).toMatch(
      /:root:has\(\.study-dock\) main,\s*:root:has\(\.study-sheet\) main\s*\{[^}]*var\(--reader-clear-h\)/,
    );
  });

  it("puts the dock below the sheet and above the page", async () => {
    await openChapter(24);
    expect(dock()).toHaveClass("study-dock");
    expect(css).toMatch(/\.study-dock\s*\{[^}]*z-index: 20/);
    expect(css).toMatch(/\.study-sheet\s*\{[^}]*z-index: 30/);
  });
});
