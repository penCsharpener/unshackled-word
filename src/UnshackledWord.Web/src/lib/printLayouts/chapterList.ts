import { chapterId, rangesOf, rangesText } from "@/lib/bible/chapterRanges";
import type { BibleStructureBook } from "@/lib/bible/types";

/** "1. Mose", "1Mo" and "1 mo" are the same name. */
const plain = (name: string) => name.toLocaleLowerCase("de").replace(/[\s.]/g, "");

function findBook(name: string, books: readonly BibleStructureBook[]) {
  const wanted = plain(name);
  const names = (b: BibleStructureBook) =>
    [b.nameDe, b.nameEn, b.abbreviationDe, b.abbreviationEn].map(plain);
  const exact = books.find((b) => names(b).includes(wanted));
  if (exact) return exact;
  const starting = books.filter((b) => names(b).some((n) => n.startsWith(wanted)));
  return starting.length === 1 ? starting[0] : undefined;
}

/**
 * Chapters as typed: "Ps; Spr 10–29, 31; 2. Mose 15" (a Bible book alone means all of it) as `chapterRanges` text.
 * `unknown`: the part that is no Bible book or no chapter of it.
 */
export function parseChapterList(
  text: string,
  books: readonly BibleStructureBook[],
): { value: string } | { unknown: string } {
  const chapters: number[] = [];
  // a comma also separates Bible books: one followed by a name
  for (const part of text.split(/[;\n]|,(?=\s*(?:\d\s*\.?\s*)?\p{L})/u)) {
    const entry = part.trim();
    if (!entry) continue;
    const match = /^((?:\d\s*\.?\s*)?[^\d]+?)\s*(\d[\d\s,–-]*)?$/u.exec(entry);
    const book = match?.[1] && findBook(match[1], books);
    if (!book) return { unknown: entry };
    const count = book.versesPerChapter.length;
    for (const range of (match[2] ?? `1-${count}`).split(",")) {
      const ends = /^\s*(\d+)\s*(?:[–-]\s*(\d+)\s*)?$/.exec(range);
      const first = Number(ends?.[1]);
      const last = Number(ends?.[2] ?? first);
      if (!ends || first < 1 || last < first || last > count) return { unknown: entry };
      for (let chapter = first; chapter <= last; chapter++) {
        chapters.push(chapterId(book.id, chapter));
      }
    }
  }
  return { value: rangesText(chapters) };
}

/** `chapterRanges` text as the reader types it: "Ps; Spr 10–29, 31". */
export function formatChapterList(
  value: string,
  books: readonly BibleStructureBook[],
  language: string,
): string {
  const byBook = new Map<number, string[]>();
  for (const [first, last] of rangesOf(value)) {
    const id = Math.floor(first / 1000);
    const [from, to] = [first % 1000, last % 1000];
    const whole = from === 1 && to === books.find((b) => b.id === id)?.versesPerChapter.length;
    const list = byBook.get(id) ?? [];
    if (!whole) list.push(from === to ? String(from) : `${from}–${to}`);
    byBook.set(id, list);
  }
  return [...byBook]
    .map(([id, list]) => {
      const book = books.find((b) => b.id === id);
      const name = language.startsWith("de") ? book?.abbreviationDe : book?.abbreviationEn;
      return `${name ?? id} ${list.join(", ")}`.trim();
    })
    .join("; ");
}
