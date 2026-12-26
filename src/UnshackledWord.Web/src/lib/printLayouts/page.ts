/**
 * One printed page as the editor "Seite erfassen" sees and sends it (roadmap 0040.10f, 0040.11f). Mirrors
 * `Domain.WebApi/PrintLayouts/PrintPageContracts.cs`; the draft logic is pure: no React, no DOM.
 */
import { api } from "@/lib/api";
import type { BookWord } from "@/lib/bible/bookLayout";

export interface PageStart {
  page: number;
  column: number;
  hebRefId: number;
  position: number;
  quotedWord: string;
  estimated: boolean;
  check?: boolean;
}

export interface PageBreak {
  hebRefId: number;
  position: number;
  emptyLinesBefore: number;
  quotedWord: string;
  check?: boolean;
}

export interface PrintPageData {
  printLayoutId: number;
  page: number;
  /** Sent back with the next write; absent if nothing is recorded for the page. */
  updatedAt?: string;
  lineCount?: number;
  columns: PageStart[];
  nextPage?: PageStart;
  breaks: PageBreak[];
  /** The caller's own suggestion for this page that still waits (roadmap 0040.12). */
  pending?: PendingSuggestion;
}

/** What is recorded for one page; it is also what a suggestion stores (`PrintPageContent`). */
export interface PageContent {
  columns?: { column: number; hebRefId: number; position: number }[];
  breaks?: { hebRefId: number; position: number; emptyLinesBefore: number }[];
  lineCount?: number | null;
  nextPage?: { hebRefId: number; position: number };
}

export interface PendingSuggestion {
  id: number;
  content: PageContent;
  createdAt: string;
  /** The page changed since the suggestion was made. */
  stale: boolean;
}

/** One suggestion as its author sees it (`PrintPageProposalResponse`). */
export interface PrintProposal {
  id: number;
  printLayoutId: number;
  printLayoutName: string;
  page: number;
  state: "pending" | "accepted" | "rejected" | "superseded";
  content: PageContent;
  createdAt: string;
  decidedAt?: string;
  reason?: string;
}

export interface SavePrintPageRequest {
  updatedAt?: string;
  columns: { column: number; hebRefId: number; position: number }[];
  breaks: { hebRefId: number; position: number; emptyLinesBefore: number }[];
  lineCount: number | null;
  nextPage?: { hebRefId: number; position: number };
}

/** A maintainer gets the saved page (200), anybody else the stored suggestion (202). */
export type SavePrintPageResponse = PrintPageData | { proposal: PrintProposal };

export const isProposal = (
  response: SavePrintPageResponse,
): response is { proposal: PrintProposal } => "proposal" in response;

const pagePath = (id: number, page: number) => `/printLayouts/${id}/pages/${page}`;

export const printPageKey = (id: number, page: number, userId: number | null) =>
  ["printLayouts", "page", id, page, userId] as const;

export const printPageApi = {
  get: (id: number, page: number, signal?: AbortSignal) =>
    api.get<PrintPageData>(pagePath(id, page), signal),
  save: (id: number, page: number, body: SavePrintPageRequest) =>
    api.put<SavePrintPageResponse>(pagePath(id, page), body),
  clear: (id: number, page: number, updatedAt: string | undefined) =>
    api.delete<PrintPageData>(
      pagePath(id, page) + (updatedAt ? `?updatedAt=${encodeURIComponent(updatedAt)}` : ""),
    ),
};

/** A word of Elb1871 as one number in reading order (the same as in `editionPages.ts`). */
export const wordKeyOf = (word: { hebRefId: number; position: number }) =>
  word.hebRefId * 1000 + word.position;
export const wordOfKey = (key: number) => ({
  hebRefId: Math.floor(key / 1000),
  position: key % 1000,
});

/** What a click on a word sets: the start of a column (0, 1), of the next page, or a paragraph. */
export type PageTool = 0 | 1 | "next" | "break";

export interface PageDraft {
  /** Per column its first word, `null` while nothing is recorded or set. */
  columns: readonly (number | null)[];
  /** Set by the user only; `null` leaves the next page as it is. */
  next: number | null;
  /** As typed; empty = a full page. */
  lineCount: string;
  /** Empty lines by word. */
  breaks: ReadonlyMap<number, number>;
}

export const startOfColumn = (data: PrintPageData, column: number) =>
  data.columns.find((c) => c.column === column + 1);

export function draftFrom(data: PrintPageData, perPage: number): PageDraft {
  return {
    columns: Array.from({ length: perPage }, (_, column) => {
      const start = startOfColumn(data, column);
      return start && !start.estimated ? wordKeyOf(start) : null;
    }),
    next: null,
    lineCount: data.lineCount === undefined ? "" : String(data.lineCount),
    breaks: new Map(data.breaks.map((b) => [wordKeyOf(b), b.emptyLinesBefore])),
  };
}

/** A stored suggestion as a draft of the page, to change it and send it again. */
export function draftFromContent(content: PageContent, perPage: number): PageDraft {
  return {
    columns: Array.from({ length: perPage }, (_, column) => {
      const start = content.columns?.find((c) => c.column === column + 1);
      return start ? wordKeyOf(start) : null;
    }),
    next: content.nextPage ? wordKeyOf(content.nextPage) : null,
    lineCount: content.lineCount == null ? "" : String(content.lineCount),
    breaks: new Map((content.breaks ?? []).map((b) => [wordKeyOf(b), b.emptyLinesBefore])),
  };
}

export type StartSource = "set" | "recorded" | "estimated";
export interface EffectiveStart {
  key: number;
  source: StartSource;
  check?: boolean;
}

function effective(
  chosen: number | null,
  stored: PageStart | undefined,
): EffectiveStart | undefined {
  const known = stored && wordKeyOf(stored);
  if (chosen !== null && (chosen !== known || stored?.estimated))
    return { key: chosen, source: "set" };
  if (!stored) return undefined;
  return {
    key: wordKeyOf(stored),
    source: stored.estimated ? "estimated" : "recorded",
    check: stored.check,
  };
}

/** Where the columns and the next page start as things stand: set, recorded or estimated. */
export function startsOf(data: PrintPageData, draft: PageDraft) {
  return {
    columns: draft.columns.map((key, column) => effective(key, startOfColumn(data, column))),
    next: effective(draft.next, data.nextPage),
  };
}

const sameBreaks = (a: ReadonlyMap<number, number>, b: ReadonlyMap<number, number>) =>
  a.size === b.size && [...a].every(([key, lines]) => b.get(key) === lines);

export function isDirty(data: PrintPageData, draft: PageDraft): boolean {
  const base = draftFrom(data, draft.columns.length);
  return (
    draft.next !== null ||
    draft.lineCount.trim() !== base.lineCount ||
    draft.columns.some((key, i) => key !== base.columns[i]) ||
    !sameBreaks(draft.breaks, base.breaks)
  );
}

export function toPageRequest(data: PrintPageData, draft: PageDraft): SavePrintPageRequest {
  const starts = startsOf(data, draft);
  const from = starts.columns[0]?.key;
  const to = starts.next && starts.next.source !== "estimated" ? starts.next.key : undefined;
  const loaded = draftFrom(data, draft.columns.length).breaks;
  const lines = draft.lineCount.trim();
  return {
    updatedAt: data.updatedAt,
    columns: draft.columns.flatMap((key, column) =>
      key === null ? [] : [{ column: column + 1, ...wordOfKey(key) }],
    ),
    breaks: [...draft.breaks]
      // a paragraph that a moved page boundary hands to a neighbour is kept by the server if it is not sent
      .filter(
        ([key, gap]) =>
          loaded.get(key) !== gap ||
          ((from === undefined || key >= from) && (to === undefined || key < to)),
      )
      .sort(([a], [b]) => a - b)
      .map(([key, emptyLinesBefore]) => ({ ...wordOfKey(key), emptyLinesBefore })),
    // anything but a whole number is refused by the server with its code
    lineCount: lines === "" ? null : /^\d{1,4}$/.test(lines) ? Number(lines) : 0,
    ...(draft.next === null ? {} : { nextPage: wordOfKey(draft.next) }),
  };
}

/**
 * The first words of the verses among `words` (those of the page) that start no paragraph yet. The first verse of a chapter
 * begins a new line anyway.
 */
export function versesWithoutBreak(
  words: readonly BookWord[],
  breaks: ReadonlyMap<number, number>,
): number[] {
  return words.flatMap(({ verse, hebRefId, position }) => {
    if (verse <= 1 || position !== 1 || hebRefId === undefined) return [];
    const key = wordKeyOf({ hebRefId, position });
    return breaks.has(key) ? [] : [key];
  });
}

/** Without the unsaved paragraphs that a moved start leaves outside the page: the server would refuse them. */
export function dropBreaksOutside(data: PrintPageData, draft: PageDraft): PageDraft {
  const { columns, next } = startsOf(data, draft);
  const from = columns[0]?.key ?? 0;
  const to = next?.key ?? Number.POSITIVE_INFINITY;
  const stored = new Set(data.breaks.map(wordKeyOf));
  const breaks = new Map(
    [...draft.breaks].filter(([key]) => stored.has(key) || (key >= from && key < to)),
  );
  return breaks.size === draft.breaks.size ? draft : { ...draft, breaks };
}

/** The user's changes against `base`, put on top of the page as it is now. */
export function rebaseDraft(
  base: PrintPageData,
  current: PrintPageData,
  draft: PageDraft,
): PageDraft {
  const perPage = draft.columns.length;
  const before = draftFrom(base, perPage);
  const now = draftFrom(current, perPage);
  const breaks = new Map(now.breaks);
  for (const [key, lines] of draft.breaks) {
    if (before.breaks.get(key) !== lines) breaks.set(key, lines);
  }
  for (const key of before.breaks.keys()) if (!draft.breaks.has(key)) breaks.delete(key);
  return {
    columns: draft.columns.map((key, i) =>
      key !== before.columns[i] ? key : (now.columns[i] ?? null),
    ),
    next: draft.next,
    lineCount: draft.lineCount.trim() !== before.lineCount ? draft.lineCount : now.lineCount,
    breaks,
  };
}

/** The first thing still to record on a page. */
export function firstTool(data: PrintPageData, draft: PageDraft, hasNext: boolean): PageTool {
  const missing = draft.columns.indexOf(null);
  if (missing >= 0) return missing as 0 | 1;
  return hasNext && (!data.nextPage || data.nextPage.estimated) ? "next" : 0;
}

/** Where the choice goes after a click. */
export function toolAfter(tool: PageTool, perPage: number, hasNext: boolean): PageTool {
  if (tool === 0 && perPage === 2) return 1;
  if ((tool === 0 || tool === 1) && hasNext) return "next";
  // the page is bounded: its paragraphs are what is left to set
  if (tool === "next") return "break";
  return tool;
}

/** Whether anything is recorded that clearing the page would remove. */
export const isRecorded = (data: PrintPageData) =>
  data.lineCount !== undefined || data.breaks.length > 0 || data.columns.some((c) => !c.estimated);
