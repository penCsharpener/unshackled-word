/**
 * The reader's own page and window settings of the book view (roadmap 0040), per browser: `uw.book.geometry` (the free
 * layout), `uw.book.stage` (what is shown of it), `uw.book.edition` (the id of a printed edition; absent = free) and
 * `uw.book.text` (the text on the pages; absent = German).
 * A stored value that is damaged or out of range counts as not set: its default applies.
 */
import { useSyncExternalStore } from "react";
import { type BookGeometry, DEFAULT_BOOK_GEOMETRY } from "./bookLayout";
import { MIN_BOOK_FONT } from "./bookStage";
import { chaptersOf, rangesText } from "./chapterRanges";
import { hasLxx } from "./lxx";

export const BOOK_GEOMETRY_KEY = "uw.book.geometry";
export const BOOK_STAGE_KEY = "uw.book.stage";
export const BOOK_EDITION_KEY = "uw.book.edition";
export const BOOK_TEXT_KEY = "uw.book.text";

/** What stands on the pages (roadmap 0042), in the order of the switch and of the key `t`. */
export const BOOK_TEXTS = ["de", "original", "lxx"] as const;
export type BookText = (typeof BOOK_TEXTS)[number];
const NEW_TESTAMENT_TEXTS = ["de", "original"] as const satisfies readonly BookText[];

/** The texts a Bible book has: the LXX ends with the Old Testament. Always the same arrays. */
export const bookTextsOf = (bookId: number): readonly BookText[] =>
  hasLxx(bookId) ? BOOK_TEXTS : NEW_TESTAMENT_TEXTS;

/** What the choice shows among these texts: without the LXX the original text; the choice itself stays. */
export const shownBookText = (chosen: BookText, texts: readonly BookText[]): BookText =>
  texts.includes(chosen) ? chosen : "original";

export interface BookStageSettings {
  /** Most pages at once. */
  maxPages: 1 | 2;
  /** Smallest font in px; below it less of the book is shown. */
  minFont: number;
}

export const DEFAULT_BOOK_STAGE: BookStageSettings = { maxPages: 2, minFont: MIN_BOOK_FONT };

export const BOOK_LIMITS = {
  linesPerColumn: { min: 30, max: 70 },
  /** In em; below 16 em the longest words do not fit into a column. */
  columnWidth: { min: 16, max: 44 },
  /** In px. */
  minFont: { min: 10, max: 20 },
} as const;

/** A single column of a page is wider. */
export const defaultColumnWidth = (columns: BookGeometry["columns"]) =>
  columns === 1 ? 34 : DEFAULT_BOOK_GEOMETRY.columnWidth;

const within = (value: unknown, { min, max }: { min: number; max: number }): value is number =>
  typeof value === "number" && value >= min && value <= max;

function fields(raw: string | null): Record<string, unknown> {
  try {
    const value: unknown = JSON.parse(raw ?? "null");
    return typeof value === "object" && value !== null ? (value as Record<string, unknown>) : {};
  } catch {
    return {};
  }
}

export function parseBookGeometry(raw: string | null): BookGeometry {
  const stored = fields(raw);
  const columns = stored.columns === 1 ? 1 : 2;
  const { linesPerColumn, columnWidth, versePerLineChapters } = stored;
  return {
    columns,
    linesPerColumn:
      within(linesPerColumn, BOOK_LIMITS.linesPerColumn) && Number.isInteger(linesPerColumn)
        ? linesPerColumn
        : DEFAULT_BOOK_GEOMETRY.linesPerColumn,
    columnWidth: within(columnWidth, BOOK_LIMITS.columnWidth)
      ? columnWidth
      : defaultColumnWidth(columns),
    versePerLine: stored.versePerLine === true,
    versePerLineChapters:
      typeof versePerLineChapters === "string" ? rangesText(chaptersOf(versePerLineChapters)) : "",
    chapterInMargin: stored.chapterInMargin === true,
    indentParagraphs: false,
  };
}

export function parseBookStage(raw: string | null): BookStageSettings {
  const { maxPages, minFont } = fields(raw);
  return {
    maxPages: maxPages === 1 ? 1 : 2,
    minFont: within(minFont, BOOK_LIMITS.minFont) ? minFont : DEFAULT_BOOK_STAGE.minFont,
  };
}

export function parseBookEdition(raw: string | null): number | undefined {
  return raw && /^[1-9]\d{0,8}$/.test(raw) ? Number(raw) : undefined;
}

export function parseBookText(raw: string | null): BookText {
  return BOOK_TEXTS.find((text) => JSON.stringify(text) === raw) ?? "de";
}

const listeners = new Set<() => void>();

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

/** One stored object; the same value while the stored text stays, so that nothing is laid out again. */
function stored<T>(key: string, parse: (raw: string | null) => T) {
  /** Used when storage is unavailable. */
  let memory: string | null = null;
  let last: { raw: string | null; value: T } | undefined;
  const get = () => {
    let raw = memory;
    try {
      raw = localStorage.getItem(key);
    } catch {
      // storage unavailable
    }
    if (!last || last.raw !== raw) last = { raw, value: parse(raw) };
    return last.value;
  };
  const set = (value: T | undefined) => {
    memory = value === undefined ? null : JSON.stringify(value);
    try {
      if (memory === null) localStorage.removeItem(key);
      else localStorage.setItem(key, memory);
    } catch {
      // storage unavailable: the choice only lasts for this page view
    }
    for (const listener of listeners) listener();
  };
  return { get, set, use: () => useSyncExternalStore(subscribe, get) };
}

const geometry = stored(BOOK_GEOMETRY_KEY, parseBookGeometry);
const stage = stored(BOOK_STAGE_KEY, parseBookStage);
const edition = stored<number | undefined>(BOOK_EDITION_KEY, parseBookEdition);

const text = stored(BOOK_TEXT_KEY, parseBookText);

export const useBookGeometry = geometry.use;
export const useBookStageSettings = stage.use;
/** The chosen printed edition; undefined = free layout. */
export const useBookEdition = edition.use;
export const setBookEdition = edition.set;
export const useBookTextChoice = text.use;
export const setBookText = (value: BookText) => text.set(value === "de" ? undefined : value);

export function nextBookText(texts: readonly BookText[]): void {
  setBookText(texts[texts.indexOf(shownBookText(text.get(), texts)) + 1] ?? "de");
}

/** Another number of columns brings its own column width. */
export function setBookGeometry(change: Partial<BookGeometry>): void {
  const now = geometry.get();
  const columnWidth =
    change.columns !== undefined && change.columns !== now.columns
      ? defaultColumnWidth(change.columns)
      : now.columnWidth;
  geometry.set({ ...now, columnWidth, ...change });
}

export function setBookStage(change: Partial<BookStageSettings>): void {
  stage.set({ ...stage.get(), ...change });
}

export function resetBookSettings(): void {
  geometry.set(undefined);
  resetBookStage();
}

export function resetBookStage(): void {
  stage.set(undefined);
}
