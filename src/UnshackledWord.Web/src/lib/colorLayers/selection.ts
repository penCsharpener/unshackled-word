import type { VerseWords } from "@/lib/bible/types";
import { selectionRange, type WordSelection } from "@/lib/notes/selection";
import type { ColorRange, ColorSpanVerse } from "./types";

/** The selected words as the server takes them: the positions per verse, exact to the word. */
export function selectionPositions(
  selection: WordSelection,
  verses: readonly VerseWords[],
): ColorSpanVerse[] {
  const { start, end } = selectionRange(selection);
  return verses.flatMap(({ verse, words }) => {
    if (verse < start.verse || verse > end.verse) return [];
    const positions = words
      .slice(
        verse === start.verse ? start.index : 0,
        verse === end.verse ? end.index + 1 : words.length,
      )
      .flatMap((word) => (word.position === undefined ? [] : [word.position]));
    return positions.length ? [{ verse, positions }] : [];
  });
}

/** The words of an existing tag again, to set it anew after a removal. */
export function rangePositions(ranges: readonly ColorRange[]): ColorSpanVerse[] {
  const verses = new Map<number, number[]>();
  for (const { verse, from, to } of ranges) {
    const positions = verses.get(verse) ?? [];
    for (let position = from; position <= to; position++) positions.push(position);
    verses.set(verse, positions);
  }
  return [...verses].map(([verse, positions]) => ({ verse, positions }));
}
