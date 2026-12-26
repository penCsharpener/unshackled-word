import type {
  ChapterOriginalVerse,
  SpeakerTagRange,
  SpeakerWordAddress,
  VerseWords,
} from "./types";

/** One original word as the speaker editor shows it (roadmap 0041.6f). */
export interface EditorWord {
  id: number;
  position: number;
  /** Only where two words share the position: its index among them. */
  occurrence?: number;
  original: string;
  /** German words linked to it; empty without a link. */
  gloss: string;
}

/** A word of the chapter: its verse and its index within the verse. */
export interface DraftWord {
  verse: number;
  index: number;
}

/** The selected words, in reading order: none, the first one, or both ends of the speech. */
export interface DraftSelection {
  first?: DraftWord;
  last?: DraftWord;
}

export function editorVerses(
  originals: readonly ChapterOriginalVerse[],
  german: readonly VerseWords[],
): ReadonlyMap<number, readonly EditorWord[]> {
  const texts = new Map<number, string>();
  for (const { words } of german) for (const word of words) texts.set(word.id, word.text);
  return new Map(
    originals.map((verse) => {
      const linked = new Map<number, string[]>();
      for (const { germanId, originalId } of verse.links) {
        const text = texts.get(germanId);
        if (text) linked.set(originalId, [...(linked.get(originalId) ?? []), text]);
      }
      const sorted = [...verse.words].sort((a, b) => a.position - b.position);
      const perPosition = new Map<number, number>();
      for (const { position } of sorted) {
        perPosition.set(position, (perPosition.get(position) ?? 0) + 1);
      }
      const seen = new Map<number, number>();
      const words = sorted.map(({ id, position, original }) => {
        const occurrence = seen.get(position) ?? 0;
        seen.set(position, occurrence + 1);
        return {
          id,
          position,
          occurrence: (perPosition.get(position) ?? 0) > 1 ? occurrence : undefined,
          original,
          gloss: linked.get(id)?.join(" ") ?? "",
        };
      });
      return [verse.verse, words];
    }),
  );
}

const isBefore = (a: DraftWord, b: DraftWord) =>
  a.verse < b.verse || (a.verse === b.verse && a.index < b.index);

/** First click: first word; second: last word, in either order; a third one starts anew. */
export function clickWord({ first, last }: DraftSelection, word: DraftWord): DraftSelection {
  if (!first || last) return { first: word };
  return isBefore(word, first) ? { first: word, last: first } : { first, last: word };
}

/** Indices of the selected words of one verse with `count` words; -1 where the verse has none. */
export function verseSelection(
  { first, last }: DraftSelection,
  verse: number,
  count: number,
): { from: number; to: number; start: number; end: number } {
  const end = last ?? first;
  if (!first || !end || verse < first.verse || verse > end.verse) {
    return { from: -1, to: -1, start: -1, end: -1 };
  }
  const isStart = verse === first.verse;
  const isEnd = verse === end.verse;
  return {
    from: isStart ? first.index : 0,
    to: isEnd ? end.index : count - 1,
    start: isStart ? first.index : -1,
    end: isEnd ? end.index : -1,
  };
}

/** The selected words in reading order; empty until the first click. */
export function selectedWords(
  selection: DraftSelection,
  verses: ReadonlyMap<number, readonly EditorWord[]>,
): EditorWord[] {
  return [...verses].flatMap(([verse, words]) => {
    const { from, to } = verseSelection(selection, verse, words.length);
    return from < 0 ? [] : words.slice(from, to + 1);
  });
}

/** The range for the API; undefined until both ends are chosen. */
export function tagRange(
  { first, last }: DraftSelection,
  verses: ReadonlyMap<number, readonly EditorWord[]>,
  chapter: { bibleBookId: number; chapter: number; level: number; tagVersion?: string },
): SpeakerTagRange | undefined {
  const address = (word: DraftWord | undefined): SpeakerWordAddress | undefined => {
    const found = word && verses.get(word.verse)?.[word.index];
    if (!word || !found) return undefined;
    const { position, occurrence } = found;
    return { verse: word.verse, position, ...(occurrence !== undefined && { occurrence }) };
  };
  const from = address(first);
  const to = address(last);
  if (!from || !to) return undefined;
  const { tagVersion, ...rest } = chapter;
  return { ...rest, from, to, ...(tagVersion && { tagVersion }) };
}
