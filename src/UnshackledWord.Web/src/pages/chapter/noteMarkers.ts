import type { VerseWords } from "@/lib/bible/types";
import { type Note, noteEndVerse, noteVerse } from "@/lib/notes/api";
import { noteMarkerWord } from "@/lib/notes/selection";

/** Words notes sit on their last shown word; verse, range, drifted and unmapped notes at the verse number. */
export function groupNotes(notes: readonly Note[], verses: readonly VerseWords[]) {
  const byVerse = new Map<number | "chapter", Note[]>();
  const byWord = new Map<string, Note[]>();
  const ranges: { start: number; end: number; own: boolean }[] = [];
  const shown = new Map(verses.map((v) => [v.verse, v]));
  for (const note of notes) {
    const verse = noteVerse(note);
    const word = verse === undefined ? undefined : noteMarkerWord(note, shown.get(verse));
    if (word !== undefined) {
      byWord.set(word, [...(byWord.get(word) ?? []), note]);
      continue;
    }
    const key = verse ?? "chapter";
    byVerse.set(key, [...(byVerse.get(key) ?? []), note]);
    const end = noteEndVerse(note);
    if (verse !== undefined && end !== undefined && end > verse) {
      ranges.push({ start: verse, end, own: note.isOwn });
    }
  }
  return { byVerse, byWord, ranges };
}
