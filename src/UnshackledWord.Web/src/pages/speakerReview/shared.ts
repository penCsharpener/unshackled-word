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

/**
 * A share 0..1 as percent with one decimal, rounded like the server's status note; never rounded up to the needed
 * 95 % (`PASSING_SHARE`), so a failed calibration does not read as passed.
 */
export const PASSING_SHARE = 0.95;

export function formatShare(share: number, language: string): string {
  const rounded = Math.round(share * 1000) / 1000;
  const shown = share < PASSING_SHARE && rounded >= PASSING_SHARE ? PASSING_SHARE - 0.001 : rounded;
  return new Intl.NumberFormat(language, { style: "percent", maximumFractionDigits: 1 }).format(
    shown,
  );
}
