import type { BibleStructureBook, ChapterRef } from "./types";

export function bookName(book: BibleStructureBook, language: string): string {
  return language.startsWith("en") ? book.nameEn : book.nameDe;
}

export function bookAbbreviation(book: BibleStructureBook, language: string): string {
  return language.startsWith("en") ? book.abbreviationEn : book.abbreviationDe;
}

export function chapterCount(book: BibleStructureBook): number {
  return book.versesPerChapter.length;
}

export function chapterPath(ref: ChapterRef): string {
  return `/bible/${ref.bookId}/${ref.chapter}`;
}

/** Integers only; with `books` the book and chapter range are validated too. */
export function parseChapterParams(
  bookId?: string,
  chapter?: string,
  books?: BibleStructureBook[],
): ChapterRef | null {
  if (bookId === undefined || chapter === undefined) return null;
  if (!/^\d+$/.test(bookId) || !/^\d+$/.test(chapter)) return null;
  const ref = { bookId: Number(bookId), chapter: Number(chapter) };
  if (ref.bookId < 1 || ref.chapter < 1) return null;
  if (!books) return ref;
  const book = books.find((b) => b.id === ref.bookId);
  if (!book || ref.chapter > chapterCount(book)) return null;
  return ref;
}

/** Previous/next chapter, crossing book boundaries; null before the first / after the last. */
export function adjacentChapter(
  books: BibleStructureBook[],
  ref: ChapterRef,
  direction: -1 | 1,
): ChapterRef | null {
  const sorted = [...books].sort((a, b) => a.id - b.id);
  const index = sorted.findIndex((b) => b.id === ref.bookId);
  const book = sorted[index];
  if (!book) return null;
  const next = ref.chapter + direction;
  if (next >= 1 && next <= chapterCount(book)) return { bookId: book.id, chapter: next };
  const neighbour = sorted[index + direction];
  if (!neighbour) return null;
  return { bookId: neighbour.id, chapter: direction === 1 ? 1 : chapterCount(neighbour) };
}
