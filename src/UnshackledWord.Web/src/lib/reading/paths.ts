import type { ChapterRef } from "@/lib/bible/types";

/** `/reading`, with the chosen chapter in the URL so the browser back button returns to it. */
export function readingOverviewPath(ref?: ChapterRef): string {
  if (!ref || !Number.isInteger(ref.bookId) || !Number.isInteger(ref.chapter)) return "/reading";
  return `/reading?book=${ref.bookId}&chapter=${ref.chapter}`;
}
