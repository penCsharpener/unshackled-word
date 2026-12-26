import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type * as ButtonModule from "@/components/Button";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { BibleStructureBook, GetSpeakerChapterResponse } from "@/lib/bible/types";
import { fixtureBooks, fixtureChapterWords } from "@/test/fixtures/bibleStructure";
import { ChapterPage } from "./ChapterPage";

/** Renders of reader words, editor words and the reader's speaker actions (one per verse and page render). */
const renders = vi.hoisted(() => new Map<string, number>());
vi.mock("@/components/Button", async (original) => {
  const actual = await original<typeof ButtonModule>();
  type Probe = { "data-word-key"?: string; "data-editor-word"?: number };
  return {
    ...actual,
    Button: (props: ButtonModule.ButtonProps & Probe) => {
      const label = props["aria-label"];
      const key = props["data-word-key"]
        ? `reader:${props["data-word-key"]}`
        : props["data-editor-word"] !== undefined
          ? `editor:${props["data-editor-word"]}`
          : label?.startsWith("Sprecher in Vers")
            ? `page:${label}`
            : undefined;
      if (key) renders.set(key, (renders.get(key) ?? 0) + 1);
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

const god = { id: 2, key: "god", nameDe: "Gott", nameEn: "God", colorRank: 0 };
const jesus = { id: 1, key: "jesus", nameDe: "Jesus", nameEn: "Jesus" };
const peter = { id: 5, key: "peter", nameDe: "Petrus", nameEn: "Peter", colorRank: 3 };

const before: GetSpeakerChapterResponse = {
  bibleBookId: 43,
  chapter: 3,
  speakers: [god, jesus],
  german: [{ verse: 3, from: 1, to: 2, speakerId: 1, origin: "source" }],
  original: [{ verse: 3, from: 1, to: 1, speakerId: 1, origin: "source" }],
};
/** Peter from verse 1 word 2 to verse 3 word 1. */
const after: GetSpeakerChapterResponse = {
  ...before,
  speakers: [jesus, peter],
  german: [1, 2, 3].map((verse) => ({ verse, from: 2, to: 3, speakerId: 5, origin: "own" })),
  original: [{ verse: 2, from: 1, to: 2, speakerId: 5, origin: "own" }],
  tagVersion: "v1",
};

const originalVerse = (verse: number) => ({
  verse,
  words: [1, 2].map((position) => ({
    id: verse * 10 + position,
    position,
    original: `λόγος${verse}${position}`,
  })),
  links: [],
});
const originals = {
  bibleBookId: 43,
  chapter: 3,
  language: "greek",
  verses: [1, 2, 3].map(originalVerse),
};

interface Sent {
  method: string;
  url: string;
  body?: Record<string, unknown>;
}

let roles: string[] | undefined;
let writeStatus = 200;
let sent: Sent[] = [];
let shown = before;
/** What `PUT`/`DELETE speakers/tags` answers to a user. */
let suggestion: "stored" | "withdrawn" | "nothing" | "stale" = "stored";
let mine: unknown[] = [];
let asked: string[] = [];

const proposal = (over: Record<string, unknown> = {}) => ({
  id: 7,
  bibleBookId: 43,
  chapter: 3,
  from: { verse: 1, position: 2 },
  to: { verse: 2, position: 1 },
  speakerId: 5,
  narrator: false,
  reset: false,
  state: "pending",
  createdAt: "2026-12-26T09:00:00Z",
  ...over,
});

function stubFetch() {
  const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      const method = init?.method ?? "GET";
      const body = init?.body ? JSON.parse(String(init.body)) : undefined;
      asked.push(url);
      if (url.includes("/speakers/proposals/mine")) {
        return json({ proposals: mine, speakers: [peter] });
      }
      if (url.includes("/meta-bible/structure")) return json({ books: [...fixtureBooks, john] });
      if (url.includes("/auth/me")) {
        return roles
          ? json({ userId: 1, email: "a@example.test", displayName: "a", roles })
          : new Response("", { status: 401 });
      }
      if (url.includes("chapterWords")) return json(fixtureChapterWords);
      if (url.includes("chapterOriginals")) return json(originals);
      if (url.includes("/speakers/chapter")) return json(shown);
      if (url.includes("/speakers")) {
        sent.push({ method, url, body });
        if (url.includes("?q=")) return json({ speakers: url.includes("Petr") ? [peter] : [] });
        if (method === "POST") return json({ ...peter, id: 9, nameDe: body.nameDe }, 201);
        if (url.includes("dryRun")) return json(after);
        if (roles?.[0] === "User") {
          if (suggestion === "stale") return json({}, 409);
          if (suggestion === "nothing") {
            const errors = { generalErrors: ["The suggestion would change nothing."] };
            return json({ errors }, 400);
          }
          if (suggestion === "withdrawn") {
            mine = [];
            return json(before);
          }
          const stored = proposal(method === "DELETE" ? { reset: true } : {});
          mine = [stored];
          return json({ proposal: stored }, 202);
        }
        if (writeStatus !== 200) return json({}, writeStatus);
        shown = method === "DELETE" ? before : after;
        return json(shown);
      }
      return json({}, 404);
    }),
  );
}

async function openChapter(entry = "/bible/43/3") {
  const router = createMemoryRouter(
    [{ path: "/bible/:bookId/:chapter", element: <ChapterPage /> }],
    { initialEntries: [entry] },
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

async function openEditor() {
  await openChapter();
  await userEvent.click(
    await screen.findByRole("button", { name: "Sprecher in Vers 2 bearbeiten" }),
  );
  await screen.findByText("λόγος21");
}

const word = (id: number) =>
  document.querySelector<HTMLButtonElement>(`[data-editor-word="${id}"]`) as HTMLButtonElement;
const click = (element: Element) => userEvent.click(element);
const button = (name: string) => screen.getByRole("button", { name });
const germanColors = (verse: number) =>
  [...document.querySelectorAll(`[data-editor-verse="${verse}"] p > span > span`)].map((e) =>
    e.getAttribute("data-speaker"),
  );
const readerColor = (id: number) =>
  document.querySelector(`[data-word-key="b${id}"]`)?.getAttribute("data-speaker") ?? null;
const writes = () => sent.filter((s) => s.method !== "GET" && !s.url.includes("dryRun"));
const changed = (snapshot: Map<string, number>, prefix: string) =>
  [...renders.keys()]
    .filter((k) => k.startsWith(prefix) && renders.get(k) !== snapshot.get(k))
    .sort();

/** Verse 1 word 2 to verse 3 word 1, clicked with "+ Vers davor / danach". */
async function selectSpeech() {
  await click(button("+ Vers davor"));
  await click(button("+ Vers danach"));
  await click(word(12));
  await click(word(31));
}

async function choosePeter() {
  await userEvent.type(screen.getByRole("searchbox", { name: "Anderer Sprecher" }), "Petr");
  await click(await screen.findByRole("option"));
}

beforeEach(async () => {
  window.HTMLElement.prototype.scrollIntoView = vi.fn();
  await i18n.changeLanguage("de");
  roles = ["Maintainer"];
  writeStatus = 200;
  sent = [];
  shown = before;
  suggestion = "stored";
  mine = [];
  asked = [];
  stubFetch();
});
afterEach(() => {
  localStorage.clear();
  renders.clear();
  vi.unstubAllGlobals();
});

describe("ChapterPage speaker editor", () => {
  it("offers anonymous readers no action and asks for no suggestions", async () => {
    roles = undefined;
    await openChapter("/bible/43/3?speakers=2");
    expect(await screen.findAllByRole("button", { name: /Vers 2/ })).not.toHaveLength(0);
    expect(screen.queryByRole("button", { name: /Sprecher in Vers/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Sprecher bearbeiten" })).not.toBeInTheDocument();
    expect(asked.filter((url) => url.includes("proposals"))).toEqual([]);
  });

  it("asks a maintainer for no own suggestions", async () => {
    await openEditor();
    expect(asked.filter((url) => url.includes("proposals"))).toEqual([]);
  });

  it("opens the editor of the verse in `?speakers=`", async () => {
    await openChapter("/bible/43/3?speakers=2#v2");
    expect(await screen.findByRole("region", { name: "Sprecher bearbeiten" })).toBeInTheDocument();
  });

  it("lets a user send a suggestion, which changes no colour and shows as pending", async () => {
    roles = ["User"];
    await openEditor();
    expect(screen.queryByRole("button", { name: "Speichern" })).not.toBeInTheDocument();
    expect(screen.queryByText("Vorschlag offen")).not.toBeInTheDocument();
    await selectSpeech();
    await choosePeter();
    expect(screen.queryByRole("button", { name: "Neu anlegen …" })).not.toBeInTheDocument();
    await waitFor(() => expect(germanColors(2).filter(Boolean)).toHaveLength(2));
    await click(button("Vorschlag senden"));
    expect(await screen.findByText("Vorschlag gesendet.")).toBeInTheDocument();
    expect(writes()[0]?.body).toMatchObject({ speakerId: 5 });
    // verses 1 and 2 after the verse, and the line in the editor
    await waitFor(() => expect(screen.getAllByText("Vorschlag offen")).toHaveLength(3));
    expect(screen.getByText("Dein Vorschlag zu Vers 1–2: Petrus")).toBeInTheDocument();
    expect(readerColor(6)).toBeNull();
  });

  it("sends a reset as suggestion", async () => {
    roles = ["User"];
    await openEditor();
    await click(word(21));
    await click(word(22));
    await click(button("Auf Quelle zurücksetzen"));
    expect(await screen.findByText("Vorschlag gesendet.")).toBeInTheDocument();
    expect(writes()[0]?.method).toBe("DELETE");
    expect(await screen.findByText(/zurück zur Quelle/)).toBeInTheDocument();
  });

  it.each([
    ["withdrawn", /offener Vorschlag für diese Stelle wurde zurückgezogen/],
    ["nothing", /würde nichts ändern/],
    ["stale", /inzwischen geändert/],
  ] as const)("tells a user: %s", async (answer, text) => {
    roles = ["User"];
    suggestion = answer;
    await openEditor();
    await selectSpeech();
    await choosePeter();
    await click(button("Vorschlag senden"));
    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it("shows the author the reason of a rejection, but not of an older replaced one", async () => {
    roles = ["User"];
    mine = [
      proposal({ state: "rejected", reason: "Jesus spricht noch." }),
      proposal({ id: 3, state: "rejected", reason: "alt" }),
    ];
    await openEditor();
    expect(await screen.findByText("Begründung: Jesus spricht noch.")).toBeInTheDocument();
    expect(screen.queryByText("Begründung: alt")).not.toBeInTheDocument();
    expect(screen.queryByText("Vorschlag offen")).not.toBeInTheDocument();
  });

  it("opens below the verse with the focus on its first word", async () => {
    await openEditor();
    await waitFor(() => expect(word(21)).toHaveFocus());
    expect(screen.getByRole("region", { name: "Sprecher bearbeiten" })).toBeInTheDocument();
    expect(button("Speichern")).toBeDisabled();
  });

  it("selects first and last word across verses and starts anew with a third click", async () => {
    await openEditor();
    await selectSpeech();
    for (const id of [12, 21, 22, 31]) expect(word(id)).toHaveAttribute("aria-pressed", "true");
    for (const id of [11, 32]) expect(word(id)).toHaveAttribute("aria-pressed", "false");
    await click(word(22));
    expect(word(22)).toHaveAttribute("aria-pressed", "true");
    expect(word(12)).toHaveAttribute("aria-pressed", "false");
  });

  it("previews, saves and shows the result in the reader without a reload", async () => {
    await openEditor();
    await selectSpeech();
    await choosePeter();
    expect(word(12).querySelector("[data-speaker]")).not.toBeNull();
    await waitFor(() => expect(germanColors(2).filter(Boolean)).toHaveLength(2));
    expect(sent.find((s) => s.url.includes("dryRun"))?.body).toEqual({
      bibleBookId: 43,
      chapter: 3,
      from: { verse: 1, position: 2 },
      to: { verse: 3, position: 1 },
      level: 200,
      speakerId: 5,
    });
    expect(readerColor(6)).toBeNull();
    await click(button("Speichern"));
    expect(await screen.findByText(/Gespeichert\./)).toBeInTheDocument();
    await waitFor(() => expect(readerColor(6)).not.toBeNull());
    expect(writes()).toHaveLength(1);
    expect(word(12)).toHaveFocus();
    expect(word(12)).toHaveAttribute("aria-pressed", "false");

    // the next write sends the version of the answer now shown
    await click(word(21));
    await click(word(22));
    await click(button("Auf Quelle zurücksetzen"));
    expect(await screen.findByText("Es gilt wieder die Quelle.")).toBeInTheDocument();
    expect(writes().at(-1)).toMatchObject({ method: "DELETE", body: { tagVersion: "v1" } });
    await waitFor(() => expect(readerColor(6)).toBeNull());
  });

  it("saves the narrator", async () => {
    await openEditor();
    await click(word(21));
    await click(word(22));
    await click(screen.getByRole("radio", { name: "Erzähler" }));
    await click(button("Speichern"));
    await screen.findByText(/Gespeichert\./);
    expect(writes()[0]?.body).toMatchObject({ narrator: true });
    expect(writes()[0]?.body).not.toHaveProperty("speakerId");
  });

  it("keeps the draft when the passage is stale and offers to reload", async () => {
    writeStatus = 409;
    await openEditor();
    await selectSpeech();
    await choosePeter();
    await click(button("Speichern"));
    expect(await screen.findByRole("alert")).toHaveTextContent("inzwischen geändert");
    expect(word(12)).toHaveAttribute("aria-pressed", "true");
    writeStatus = 200;
    shown = { ...before, tagVersion: "v7" };
    await click(button("Neu laden"));
    await waitFor(() => expect(screen.queryByRole("alert")).not.toBeInTheDocument());
    expect(word(12)).toHaveAttribute("aria-pressed", "true");
    await click(button("Speichern"));
    await screen.findByText(/Gespeichert\./);
    expect(writes().at(-1)?.body).toMatchObject({ tagVersion: "v7" });
  });

  it("keeps the draft when saving fails", async () => {
    writeStatus = 500;
    await openEditor();
    await selectSpeech();
    await choosePeter();
    await click(button("Speichern"));
    expect(await screen.findByRole("alert")).toHaveTextContent("Speichern fehlgeschlagen");
    expect(word(12)).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("radio", { name: "Petrus" })).toBeChecked();
  });

  it("creates a speaker and chooses it", async () => {
    await openEditor();
    await userEvent.type(screen.getByRole("searchbox", { name: "Anderer Sprecher" }), "Ein Engel");
    expect(await screen.findByText("Kein Sprecher gefunden.")).toBeInTheDocument();
    await click(button("Neu anlegen …"));
    expect(screen.getByRole("textbox", { name: "Name auf Deutsch" })).toHaveValue("Ein Engel");
    await userEvent.type(screen.getByRole("textbox", { name: "Name auf Englisch" }), "An angel");
    await click(button("Anlegen"));
    const chip = await screen.findByRole("radio", { name: "Ein Engel" });
    expect(chip).toBeChecked();
    expect(chip).toHaveFocus();
  });

  it("moves through the speakers with the arrow keys and closes with Escape", async () => {
    await openEditor();
    screen.getByRole("radio", { name: "Erzähler" }).focus();
    await userEvent.keyboard("{ArrowRight}");
    expect(screen.getByRole("radio", { name: "Jesus" })).toBeChecked();
    await click(word(21));
    await userEvent.keyboard("{Escape}");
    expect(word(21)).toHaveAttribute("aria-pressed", "false");
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("region", { name: "Sprecher bearbeiten" })).not.toBeInTheDocument();
    expect(button("Sprecher in Vers 2 bearbeiten")).toHaveFocus();
  });

  it("renders neither the page nor reader words while used, and only the changed verse on a click", async () => {
    await openEditor();
    await click(button("+ Vers davor"));
    await click(button("+ Vers danach"));
    let snapshot = new Map(renders);
    await click(word(12));
    expect(changed(snapshot, "editor:")).toEqual(["editor:11", "editor:12"]);

    snapshot = new Map(renders);
    await click(word(21));
    expect(changed(snapshot, "editor:")).toEqual([
      "editor:11",
      "editor:12",
      "editor:21",
      "editor:22",
    ]);
    await choosePeter();
    await waitFor(() => expect(germanColors(2).filter(Boolean)).toHaveLength(2));
    expect(changed(snapshot, "reader:")).toEqual([]);
    expect(changed(snapshot, "page:")).toEqual([]);
  });
});
