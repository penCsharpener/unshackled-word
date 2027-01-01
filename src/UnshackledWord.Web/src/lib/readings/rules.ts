import { LIBRARY_LIMITS } from "@/lib/library/types";

export interface PageRange {
  from: number;
  to: number;
}

const contains = (outer: PageRange, inner: PageRange) =>
  inner.from >= outer.from && inner.to <= outer.to;

/** A typed page number; null for anything that is none. */
export function page(value: string): number | null {
  const text = value.trim();
  const number = /^\d{1,5}$/.test(text) ? Number(text) : 0;
  return number >= 1 && number <= LIBRARY_LIMITS.maxPage ? number : null;
}

/**
 * The pages a reader may choose as their own: the book's and those stored, and both together where they overlap or
 * adjoin (they differ once the book is corrected). Mirrors `ReadingRules.MayUse` of the server.
 */
export function mayUse(wanted: PageRange, book: PageRange, stored: PageRange): boolean {
  if (wanted.from > wanted.to) return false;
  if (contains(book, wanted) || contains(stored, wanted)) return true;
  const connected = book.from <= stored.to + 1 && stored.from <= book.to + 1;
  const both = { from: Math.min(book.from, stored.from), to: Math.max(book.to, stored.to) };
  return connected && contains(both, wanted);
}

/** Today as `yyyy-MM-dd` in the time zone of the browser. */
export function localToday(now = new Date()): string {
  const two = (value: number) => String(value).padStart(2, "0");
  return `${now.getFullYear()}-${two(now.getMonth() + 1)}-${two(now.getDate())}`;
}
