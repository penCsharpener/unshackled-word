import { bookName, chapterPath } from "@/lib/bible/books";
import type { BibleStructureBook, Speaker } from "@/lib/bible/types";

export function passageLabel(
  books: readonly BibleStructureBook[] | undefined,
  language: string,
  bookId: number,
  chapter: number,
  from: number,
  to: number,
) {
  const book = books?.find((b) => b.id === bookId);
  const name = book ? bookName(book, language) : String(bookId);
  return `${name} ${chapter},${from}${to === from ? "" : `–${to}`}`;
}

/** The reader at a verse; with `edit` the speaker editor of that verse opens (`?speakers=`). */
export const passageHref = (bookId: number, chapter: number, verse: number, edit = false) =>
  `${chapterPath({ bookId, chapter })}${edit ? `?speakers=${verse}` : ""}#v${verse}`;

export function speakerName(speakers: readonly Speaker[], id: number, language: string): string {
  const speaker = speakers.find((s) => s.id === id);
  if (!speaker) return `#${id}`;
  return language.startsWith("de") ? speaker.nameDe : speaker.nameEn;
}
