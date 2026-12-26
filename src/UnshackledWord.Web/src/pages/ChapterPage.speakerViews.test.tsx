import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { READER_LEFT_KEY } from "@/lib/bible/readerSettings";
import { type SpeakerSetting, setSpeakerSetting } from "@/lib/bible/speakerSetting";
import type * as SpeakersModule from "@/lib/bible/speakers";
import { speakerKeys } from "@/lib/bible/speakers";
import type {
  GetChapterOriginalsResponse,
  GetLxxChapterResponse,
  GetSpeakerChapterResponse,
  GetSyntaxChapterResponse,
  LxxWord,
} from "@/lib/bible/types";
import { fixtureBooks } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";

vi.mock("@mdxeditor/editor", () => import("@/test/mdxEditorMock"));

/** Renders per original word: every word of the three views asks once per render for its colour. */
const renders = vi.hoisted(() => new Map<string, number>());
vi.mock("@/lib/bible/speakers", async (importOriginal) => {
  const actual = await importOriginal<typeof SpeakersModule>();
  return {
    ...actual,
    useOriginalSpeaker: (...args: Parameters<typeof actual.useOriginalSpeaker>) => {
      const key = String(args[1]);
      renders.set(key, (renders.get(key) ?? 0) + 1);
      return actual.useOriginalSpeaker(...args);
    },
  };
});

/** Words 900 and 901: God, 902: Jesus, 903: narrator. */
const speakers: GetSpeakerChapterResponse = {
  bibleBookId: 19,
  chapter: 10,
  speakers: [
    { id: 2, key: "god", nameDe: "Gott", nameEn: "God", colorRank: 0 },
    { id: 1, key: "jesus", nameDe: "Jesus", nameEn: "Jesus" },
  ],
  german: [],
  original: [
    { verse: 1, from: 1, to: 2, speakerId: 2, origin: "source" },
    { verse: 1, from: 3, to: 3, speakerId: 1, origin: "source" },
  ],
};

const hebrew = ["לָמָה", "יְהוָה", "תַּעֲמֹד", "בְּרָחוֹק"];
const originals: GetChapterOriginalsResponse = {
  bibleBookId: 19,
  chapter: 10,
  language: "hebrew",
  verses: [
    {
      verse: 1,
      words: hebrew.map((original, at) => ({ id: 900 + at, position: at + 1, original })),
      links: [],
    },
  ],
};

const lxxWord = (
  id: number,
  greek: string,
  hebrewWordIds?: number[],
  proposedHebrewWordIds?: number[],
): LxxWord => ({ id, position: id, greek, hebrewWordIds, proposedHebrewWordIds });

const lxx: GetLxxChapterResponse = {
  bibleBookId: 19,
  chapter: 10,
  verses: [
    {
      hebRefId: 19010001,
      verse: 1,
      units: [
        {
          lxxVerseId: 1,
          bibleBookId: 19,
          chapter: 9,
          verse: 22,
          subverse: 0,
          ref: "Ps.9:22",
          textForm: "",
          mapKind: "one",
          isAddition: false,
          differsFromHebrew: true,
          words: [
            lxxWord(1, "αγρ", [900]),
            lxxWord(2, "βητα", [900, 901]),
            lxxWord(3, "γαμμα", [901, 902]),
            lxxWord(4, "δελτα"),
            lxxWord(5, "εψιλον", [903]),
            lxxWord(6, "ζητα", [900], [900]),
            lxxWord(7, "ητα", [999]),
            lxxWord(8, "θητα", [902]),
          ],
        },
      ],
    },
  ],
};

const syntax: GetSyntaxChapterResponse = {
  bibleBookId: 19,
  chapter: 10,
  language: "hebrew",
  verses: [
    {
      hebRefId: 19010001,
      verse: 1,
      // 901 has no MACULA counterpart and stays muted
      words: [
        { stepWordId: 900, relation: "adv" },
        { stepWordId: 902, relation: "v" },
        { stepWordId: 903, relation: "p" },
      ],
    },
  ],
};

const mapping = {
  bibleBookId: 19,
  chapter: 10,
  verse: 1,
  language: "hebrew",
  editingEnabled: false,
  germanWords: [{ id: 1, position: 1, word: "Warum" }],
  originalWords: originals.verses[0]?.words,
  links: [],
};

function stubFetch() {
  const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
    const url = String(input);
    const json = (body: unknown) => new Response(JSON.stringify(body));
    if (url.includes("/meta-bible/structure")) return json({ books: fixtureBooks });
    if (url.includes("/auth/me")) return new Response("", { status: 401 });
    if (url.includes("/revision/levels")) return json([]);
    if (url.includes("/speakers/")) return json(speakers);
    if (url.includes("/lxx/chapter/")) return json(lxx);
    if (url.includes("/syntax/chapter/")) return json(syntax);
    if (url.includes("/chapterOriginals/")) return json(originals);
    if (url.includes("/verseMapping/")) return json(mapping);
    if (url.includes("/chapterCrossReferences/") || url.includes("/similarVerses/"))
      return json({ verses: [] });
    if (url.includes("chapterWords"))
      return json({
        bibleBookId: 19,
        chapter: 10,
        words: [{ id: 1, verse: 1, positionInVerse: 1, wordInContext: "Warum" }],
      });
    return new Response("{}", { status: 404 });
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

const requests = (fetchMock: ReturnType<typeof stubFetch>, part: string) =>
  fetchMock.mock.calls.filter(([input]) => String(input).includes(part));

async function openChapter() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: ["/bible/19/10"] },
  );
  render(
    <QueryClientProvider client={client}>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
  await screen.findByText("Warum");
  return client;
}

/** Side columns, with `tool` in the left one. */
function columns(tool: "syntax" | "lxx" | "original") {
  localStorage.setItem(READER_LEFT_KEY, tool);
  vi.stubGlobal(
    "matchMedia",
    (query: string) =>
      ({
        matches: true,
        media: query,
        addEventListener: () => {},
        removeEventListener: () => {},
      }) as unknown as MediaQueryList,
  );
}

const choose = (setting: SpeakerSetting) => act(() => setSpeakerSetting(setting));
/** The element that carries the colour of the word with this text. */
const colorOf = (text: string) =>
  screen.getByText(text).closest("[data-speaker]")?.getAttribute("data-speaker") ?? null;
const scopeOf = (text: string) =>
  screen.getByText(text).closest("[data-speakers]")?.getAttribute("data-speakers") ?? null;
const changedSince = (before: Map<string, number>) =>
  [...renders.keys()].filter((k) => renders.get(k) !== before.get(k)).sort();

beforeEach(async () => {
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  await i18n.changeLanguage("de");
});
afterEach(() => {
  setSpeakerSetting("off");
  localStorage.clear();
  renders.clear();
  vi.unstubAllGlobals();
});

/** Shared course of a view: nothing while off, then colours that arrive, switching without a render. */
async function runView(word: string, colored: string[]) {
  const fetchMock = stubFetch();
  const client = await openChapter();
  await screen.findByText(word);
  expect(requests(fetchMock, "/speakers/")).toHaveLength(0);
  expect(colorOf(word)).toBeNull();
  const off = new Map(renders);
  choose("all");
  await waitFor(() => expect(colorOf(word)).toBe("1"));
  expect(changedSince(off)).toEqual(colored);
  expect(scopeOf(word)).toBe("all");

  const shown = new Map(renders);
  choose("jesus");
  expect(scopeOf(word)).toBe("jesus");
  choose("off");
  expect(scopeOf(word)).toBeNull();
  choose("all");
  expect(changedSince(shown)).toEqual([]);
  expect(requests(fetchMock, "/speakers/")).toHaveLength(1);
  return client;
}

/** The editor writes its answer into the speaker query of the chapter. */
const save = (client: QueryClient) =>
  act(() => {
    client.setQueryData(speakerKeys.chapter(19, 10, 200), {
      ...speakers,
      original: [{ verse: 1, from: 1, to: 4, speakerId: 1, origin: "own" }],
    });
  });

describe("speaker colours of the original text views (0041.5g)", () => {
  it("Satzbau: every word, also one without syntax data, and a save", async () => {
    columns("syntax");
    const client = await runView("לָמָה", ["900", "901", "902"]);
    expect(hebrew.map(colorOf)).toEqual(["1", "1", "jesus", null]);
    expect(screen.getByText("יְהוָה").closest("button")?.className).toContain("syntax-muted");
    save(client);
    await waitFor(() => expect(hebrew.map(colorOf)).toEqual(Array(4).fill("jesus")));
  });

  it("LXX: the speaker of all linked Hebrew words, over confirmed links only", async () => {
    columns("lxx");
    // words with several links are keyed by the list of their ids
    const client = await runView("αγρ", ["900", "900,901", "902"]);
    const greek = ["αγρ", "βητα", "γαμμα", "δελτα", "εψιλον", "ζητα", "ητα", "θητα"];
    expect(greek.map(colorOf)).toEqual(["1", "1", null, null, null, null, null, "jesus"]);
    save(client);
    await waitFor(() =>
      expect(greek.map(colorOf)).toEqual([
        "jesus",
        "jesus",
        "jesus",
        null,
        "jesus",
        null,
        null,
        "jesus",
      ]),
    );
  });

  it("eye view: the words below the verse, and no originals are loaded while off", async () => {
    const fetchMock = stubFetch();
    const client = await openChapter();
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: /^Grundtext von Vers 1/ }));
    const panel = await screen.findByRole("region", { name: /^Grundtext .*10,1$/ });
    expect(within(panel).getByText("לָמָה")).toBeInTheDocument();
    expect(requests(fetchMock, "/chapterOriginals/")).toHaveLength(0);
    expect(requests(fetchMock, "/speakers/")).toHaveLength(0);

    const off = new Map(renders);
    choose("all");
    await waitFor(() => expect(colorOf("לָמָה")).toBe("1"));
    expect(hebrew.map(colorOf)).toEqual(["1", "1", "jesus", null]);
    // the narrator's word is not rendered again
    expect(renders.get("903")).toBe(off.get("903"));
    expect(scopeOf("לָמָה")).toBe("all");

    const shown = new Map(renders);
    choose("jesus");
    choose("all");
    expect(changedSince(shown)).toEqual([]);
    save(client);
    await waitFor(() => expect(colorOf("בְּרָחוֹק")).toBe("jesus"));
  });
});
