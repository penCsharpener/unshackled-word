import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type * as ButtonModule from "@/components/Button";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { type SpeakerSetting, setSpeakerSetting } from "@/lib/bible/speakerSetting";
import type { BibleStructureBook, GetSpeakerChapterResponse } from "@/lib/bible/types";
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

const john: BibleStructureBook = {
  id: 43,
  testament: "nt",
  nameDe: "Johannes",
  nameEn: "John",
  abbreviationDe: "Joh",
  abbreviationEn: "John",
  versesPerChapter: Array<number>(21).fill(20),
};

/** Verse 2 from the second word: God; verse 3 words 1 and 2: Jesus. */
const speakers: GetSpeakerChapterResponse = {
  bibleBookId: 43,
  chapter: 3,
  speakers: [
    { id: 2, key: "god", nameDe: "Gott", nameEn: "God", colorRank: 0 },
    { id: 1, key: "jesus", nameDe: "Jesus", nameEn: "Jesus" },
  ],
  german: [
    { verse: 2, from: 2, to: 3, speakerId: 2, origin: "source" },
    { verse: 3, from: 1, to: 2, speakerId: 1, origin: "source" },
  ],
  original: [],
};

function stubFetch(answer: () => Response = () => new Response(JSON.stringify(speakers))) {
  const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
    const url = String(input);
    if (url.includes("/meta-bible/structure")) {
      return new Response(JSON.stringify({ books: [...fixtureBooks, john] }));
    }
    if (url.includes("/auth/me")) return new Response("", { status: 401 });
    if (url.includes("/speakers/")) return answer();
    if (url.includes("chapterWords")) return new Response(JSON.stringify(fixtureChapterWords));
    return new Response("{}", { status: 404 });
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

async function openChapter() {
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: ["/bible/43/3"] },
  );
  const view = render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  await screen.findByText("Dieser");
  return view;
}

const speakerRequests = (fetchMock: ReturnType<typeof stubFetch>) =>
  fetchMock.mock.calls.filter(([input]) => String(input).includes("/speakers/"));
const colorOf = (id: number) =>
  document.querySelector(`[data-word-key="b${id}"]`)?.getAttribute("data-speaker") ?? null;
const chapter = () => document.querySelector("article");
const choose = (setting: SpeakerSetting) => act(() => setSpeakerSetting(setting));
const changedSince = (before: Map<string, number>) =>
  [...wordRenders.keys()].filter((k) => wordRenders.get(k) !== before.get(k)).sort();

beforeEach(async () => {
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  await i18n.changeLanguage("de");
});
afterEach(() => {
  setSpeakerSetting("off");
  localStorage.clear();
  wordRenders.clear();
  vi.unstubAllGlobals();
});

describe("ChapterPage speaker colours", () => {
  it("asks for no speakers while they are off", async () => {
    const fetchMock = stubFetch();
    await openChapter();
    expect(speakerRequests(fetchMock)).toHaveLength(0);
    expect(chapter()).not.toHaveAttribute("data-speakers");
  });

  it("renders only the words that get a speaker, and no word on switching (render count)", async () => {
    const fetchMock = stubFetch();
    await openChapter();
    let before = new Map(wordRenders);
    choose("all");
    await screen.findByRole("region", { name: "Sprecher in diesem Kapitel" });
    expect(changedSince(before)).toEqual(["b10", "b6", "b7", "b9"]);
    expect([5, 6, 7, 8, 9, 10, 11].map(colorOf)).toEqual([
      null,
      "1",
      "1",
      null,
      "jesus",
      "jesus",
      null,
    ]);
    expect(String(speakerRequests(fetchMock)[0]?.[0])).toContain(
      "/speakers/chapter/43/3?level=200",
    );

    before = new Map(wordRenders);
    choose("jesus");
    expect(chapter()).toHaveAttribute("data-speakers", "jesus");
    expect(screen.getAllByRole("listitem").map((e) => e.textContent)).toContain("Jesus");
    expect(screen.queryByText("Gott")).not.toBeInTheDocument();
    choose("off");
    expect(chapter()).not.toHaveAttribute("data-speakers");
    expect(screen.queryByRole("region", { name: "Sprecher in diesem Kapitel" })).toBeNull();
    choose("all");
    expect(changedSince(before)).toEqual([]);
    expect(speakerRequests(fetchMock)).toHaveLength(1);
  });

  it("remembers the choice and offers a retry after an error", async () => {
    let fail = true;
    stubFetch(() =>
      fail ? new Response("{}", { status: 500 }) : new Response(JSON.stringify(speakers)),
    );
    localStorage.setItem("uw.reader.speakers", "all");
    await openChapter();
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Die Sprecher konnten nicht geladen werden.",
    );
    expect(colorOf(9)).toBeNull();
    fail = false;
    await userEvent.click(screen.getByRole("button", { name: "Erneut versuchen" }));
    await waitFor(() => expect(colorOf(9)).toBe("jesus"));
  });
});
