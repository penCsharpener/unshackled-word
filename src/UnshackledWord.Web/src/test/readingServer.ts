import { vi } from "vitest";
import type { BibleStructureBook } from "@/lib/bible/types";
import type { BookOverview, PassOverview, ReadingPass } from "@/lib/reading/api";
import { fixtureBooks } from "@/test/fixtures/bibleStructure";

const john: BibleStructureBook = {
  id: 43,
  testament: "nt",
  nameDe: "Johannes",
  nameEn: "John",
  abbreviationDe: "Joh",
  abbreviationEn: "John",
  versesPerChapter: [21, 25, 36],
};

/** Verses per chapter of the fake Bible: Genesis 3 + 3, John 4 + 5 + 6. */
export const FAKE_CHAPTERS: Record<number, number[]> = { 1: [3, 3], 43: [4, 5, 6] };
const BOOK_ORDER = [1, 43];

export interface FakePass extends ReadingPass {
  ticks: Set<string>;
}

export interface FakeReadingServer {
  passes: FakePass[];
  /** the chapter marked last, as `book:chapter` */
  last: Map<number, string>;
  puts: { url: string; body: { passId?: number; verses: number[]; read: boolean } }[];
  requests: string[];
  nextId: number;
  /** set: marking waits for it, like a slow connection */
  gate?: Promise<void>;
}

const tickKey = (book: number, chapter: number, verse: number) => `${book}:${chapter}:${verse}`;

export function fakePass(
  server: FakeReadingServer,
  name: string,
  options: { active?: boolean; finished?: boolean; ticks?: [number, number, number][] } = {},
): FakePass {
  const pass: FakePass = {
    id: server.nextId++,
    name,
    isActive: options.active ?? false,
    startedAt: "2026-12-01T10:00:00Z",
    finishedAt: options.finished ? "2026-12-20T10:00:00Z" : undefined,
    readVerses: 0,
    totalVerses: 0,
    ticks: new Set((options.ticks ?? []).map(([b, c, v]) => tickKey(b, c, v))),
  };
  server.passes.push(pass);
  return pass;
}

export function newServer(): FakeReadingServer {
  return { passes: [], last: new Map(), puts: [], requests: [], nextId: 7 };
}

const totalVerses = BOOK_ORDER.flatMap((b) => FAKE_CHAPTERS[b] as number[]).reduce(
  (a, b) => a + b,
  0,
);

function summary(pass: FakePass): ReadingPass {
  const { ticks, ...rest } = pass;
  return { ...rest, readVerses: ticks.size, totalVerses };
}

function overview(server: FakeReadingServer, pass: FakePass): PassOverview {
  const books: BookOverview[] = BOOK_ORDER.map((bookId) => {
    const chapters = (FAKE_CHAPTERS[bookId] as number[]).map((total, i) => ({
      chapter: i + 1,
      total,
      read: [...pass.ticks].filter((k) => k.startsWith(`${bookId}:${i + 1}:`)).length,
    }));
    return {
      bookId,
      chapters,
      read: chapters.reduce((a, c) => a + c.read, 0),
      total: chapters.reduce((a, c) => a + c.total, 0),
    };
  });
  const last = server.last.get(pass.id);
  const [lastBook, lastChapter] = last ? last.split(":").map(Number) : [];
  return {
    passId: pass.id,
    name: pass.name,
    read: pass.ticks.size,
    total: totalVerses,
    lastChapter: last ? { bookId: lastBook as number, chapter: lastChapter as number } : undefined,
    books,
  };
}

/** Stubs `fetch` with an in-memory server of read-throughs; `signedIn` false answers 401 for the session. */
export function stubReadingServer(server: FakeReadingServer, signedIn = true) {
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      const method = init?.method ?? "GET";
      const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
      const body = init?.body ? JSON.parse(String(init.body)) : undefined;
      server.requests.push(`${method} ${url.replace(/^.*\/api/, "")}`);
      if (url.includes("/meta-bible/structure")) return json({ books: [...fixtureBooks, john] });
      if (url.includes("/auth/me"))
        return signedIn
          ? json({ userId: 1, email: "a@b.c", displayName: "Ada" })
          : new Response("", { status: 401 });
      const passMatch = /\/reading\/passes(?:\/(\d+))?(\/overview)?$/.exec(url);
      if (passMatch) {
        const pass = server.passes.find((p) => p.id === Number(passMatch[1]));
        if (!passMatch[1]) {
          if (method === "POST") {
            for (const p of server.passes) p.isActive = false;
            const created = fakePass(server, body.name, { active: true });
            return json(summary(created), 201);
          }
          return json({ passes: server.passes.map(summary) });
        }
        if (!pass) return new Response("", { status: 404 });
        if (passMatch[2]) return json(overview(server, pass));
        if (method === "DELETE") {
          server.passes = server.passes.filter((p) => p !== pass);
          return new Response(null, { status: 204 });
        }
        if (method === "PATCH") {
          if (body.name) pass.name = body.name;
          if (body.active) {
            for (const p of server.passes) p.isActive = false;
            pass.isActive = true;
            pass.finishedAt = undefined;
          }
          if (body.finished) {
            pass.isActive = false;
            pass.finishedAt = "2026-12-21T10:00:00Z";
          }
          return json(summary(pass));
        }
      }
      const bookMatch = /\/reading\/book\/(\d+)$/.exec(url);
      if (bookMatch) {
        const book = Number(bookMatch[1]);
        const pass = server.passes.find((p) => p.id === body.passId);
        if (!pass) return new Response("", { status: 404 });
        if (pass.finishedAt) return new Response("", { status: 409 });
        server.puts.push({ url, body });
        let changed = 0;
        (FAKE_CHAPTERS[book] as number[]).forEach((total, i) => {
          if (body.chapter !== undefined && body.chapter !== i + 1) return;
          for (let v = 1; v <= total; v++) {
            const key = tickKey(book, i + 1, v);
            if (pass.ticks.has(key) === body.read) continue;
            if (body.read) pass.ticks.add(key);
            else pass.ticks.delete(key);
            changed++;
          }
        });
        return json({ passId: pass.id, changed });
      }
      const chapterMatch = /\/reading\/chapter\/(\d+)\/(\d+)(?:\?passId=(\d+))?$/.exec(url);
      if (chapterMatch) {
        const [, book, chapter, passId] = chapterMatch.map(Number);
        if (method === "PUT") await server.gate;
        const pass = server.passes.find((p) => p.id === (method === "PUT" ? body.passId : passId));
        if (!pass) return json({ verses: [] });
        if (method === "GET") {
          const verses = [...pass.ticks]
            .map((k) => k.split(":").map(Number))
            .filter(([b, c]) => b === book && c === chapter)
            .map(([, , v]) => v as number)
            .sort((a, b) => a - b);
          return json({ passId: pass.id, passName: pass.name, verses });
        }
        if (pass.finishedAt) return new Response("", { status: 409 });
        server.puts.push({ url, body });
        const changed: number[] = [];
        for (const v of body.verses as number[]) {
          const key = tickKey(book as number, chapter as number, v);
          if (pass.ticks.has(key) === body.read) continue;
          if (body.read) pass.ticks.add(key);
          else pass.ticks.delete(key);
          changed.push(v);
        }
        // like the real one: the chapter of the newest tick that is left
        const [lastBook, lastChapter] = [...pass.ticks].at(-1)?.split(":") ?? [];
        if (lastBook) server.last.set(pass.id, `${lastBook}:${lastChapter}`);
        else server.last.delete(pass.id);
        return json({ passId: pass.id, changed });
      }
      return json({});
    }),
  );
}
