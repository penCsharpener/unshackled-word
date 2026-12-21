import type { ChapterRef } from "@/lib/bible/types";
import type { PassOverview } from "./api";

interface FlatChapter extends ChapterRef {
  read: number;
  total: number;
  firstVerse?: number;
}

const flatten = (overview: PassOverview): FlatChapter[] =>
  overview.books.flatMap((book) =>
    book.chapters.map((c) => ({
      bookId: book.bookId,
      chapter: c.chapter,
      read: c.read,
      total: c.total,
      firstVerse: c.firstVerse,
    })),
  );

/**
 * The chapter "Weiterlesen" opens (roadmap 0038.3f): the chapter marked last while it has unread verses, else the next chapter;
 * after the last chapter of the Bible the first unread one. An empty read-through starts at the first chapter. Undefined
 * when everything is read. `partial` says the chapter has ticks, so its first unread verse is worth looking up.
 */
export function resumeChapter(
  overview: PassOverview,
): (ChapterRef & { partial: boolean; verses: number[] }) | undefined {
  const chapters = flatten(overview);
  if (chapters.length === 0 || overview.read >= overview.total) return undefined;
  const firstUnread = chapters.find((c) => c.read < c.total);
  const of = (c: FlatChapter | undefined) =>
    c && {
      bookId: c.bookId,
      chapter: c.chapter,
      verses: chapterVerses(c),
      partial: c.read > 0 && c.read < c.total,
    };
  const last = overview.lastChapter;
  const index = last
    ? chapters.findIndex((c) => c.bookId === last.bookId && c.chapter === last.chapter)
    : -1;
  if (index < 0) return of(overview.read === 0 ? chapters[0] : firstUnread);
  const current = chapters[index] as FlatChapter;
  if (current.read < current.total) return of(current);
  return of(chapters[index + 1] ?? firstUnread);
}

/** The verse numbers of a chapter from its overview entry. */
export function chapterVerses(chapter: { total: number; firstVerse?: number }): number[] {
  const first = chapter.firstVerse ?? 1;
  return Array.from({ length: chapter.total }, (_, i) => first + i);
}

/** First of `verses` that is not in `read`; undefined when all are read. */
export function firstUnreadVerse(
  verses: readonly number[],
  read: readonly number[],
): number | undefined {
  const done = new Set(read);
  return verses.find((verse) => !done.has(verse));
}
