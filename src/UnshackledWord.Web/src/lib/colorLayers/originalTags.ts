import { createContext } from "react";
import type { PlacedRun } from "@/lib/bible/colorShapes";
import type { ChapterOriginalVerse, VerseWords, WordToken } from "@/lib/bible/types";
import { chapterRuns } from "./store";
import type { ColorStyle, ColorTag } from "./types";

/**
 * The colour tags on Grundtext and Septuagint (roadmap 0044.9f). A tag names original words by verse, position and, where
 * two words share a position, occurrence; a Septuagint word takes the tags of the Hebrew words it is linked to.
 */
export interface OriginalPlace {
  verse: number;
  position: number;
  occurrence: number;
}

/** One original word of a surface, in reading order. */
export interface OriginalTagWord {
  chapter: number;
  verse: number;
  /** Where it stands in the Grundtext; several or none for a Septuagint word. */
  places: readonly OriginalPlace[];
}

export interface OriginalChapterTags {
  tags: readonly ColorTag[];
  styles: readonly ColorStyle[];
}

/** The tags of the shown chapters, filled by the store of the page and read by every surface with original words. */
export class OriginalTagStore {
  private chapters = new Map<number, { signature: string; value: OriginalChapterTags }>();
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  /** The same object as long as the chapter looks the same; none without tags on original words. */
  of = (chapter: number): OriginalChapterTags | undefined => this.chapters.get(chapter)?.value;

  set(
    chapters: readonly {
      chapter?: number;
      tags: readonly ColorTag[];
      styles: readonly ColorStyle[];
    }[],
  ): void {
    const next = new Map<number, { signature: string; value: OriginalChapterTags }>();
    for (const { chapter, tags, styles } of chapters) {
      if (chapter === undefined) continue;
      if (!tags.some((t) => t.original?.length || t.originalShared?.length)) continue;
      const signature = JSON.stringify([tags, styles]);
      const before = this.chapters.get(chapter);
      next.set(
        chapter,
        before?.signature === signature ? before : { signature, value: { tags, styles } },
      );
    }
    this.chapters = next;
    for (const listener of this.listeners) listener();
  }
}

/** Set by the reader, so that the panels deep in it find the tags; the store itself never changes. */
export const OriginalTagsContext = createContext<OriginalTagStore | undefined>(undefined);

/** Where every word of the Grundtext of the verses stands, by its id. */
export function originalPlaces(verses: Iterable<ChapterOriginalVerse>): Map<number, OriginalPlace> {
  const places = new Map<number, OriginalPlace>();
  for (const { verse, words } of verses) {
    const seen = new Map<number, number>();
    for (const { id, position } of words) {
      const occurrence = seen.get(position) ?? 0;
      seen.set(position, occurrence + 1);
      places.set(id, { verse, position, occurrence });
    }
  }
  return places;
}

/**
 * The runs over `words` in their running indexes, and the letter classes by index. Every chapter goes through
 * `chapterRuns` with its words as made-up German ones, so precedence and joining are those of the German text.
 */
export function originalRuns(
  words: readonly OriginalTagWord[],
  chapterTags: (chapter: number) => OriginalChapterTags | undefined,
): { runs: PlacedRun[]; letters: Map<number, string> } {
  const runs: PlacedRun[] = [];
  const letters = new Map<number, string>();
  for (let start = 0; start < words.length; ) {
    const { chapter } = words[start] as OriginalTagWord;
    let end = start + 1;
    while (words[end]?.chapter === chapter) end++;
    const tags = chapterTags(chapter);
    if (tags) {
      // position = index within the chapter, so that neighbouring words are neighbouring positions
      const verses: VerseWords[] = [];
      for (let i = start; i < end; i++) {
        const { verse } = words[i] as OriginalTagWord;
        if (verses.at(-1)?.verse !== verse) verses.push({ verse, words: [] });
        verses.at(-1)?.words.push({ id: i - start, position: i - start } as WordToken);
      }
      const found = chapterRuns({
        verses,
        styles: tags.styles,
        tags: tags.tags.map((tag) => ({ ...tag, german: rangesOf(tag, words, start, end) })),
      });
      for (const run of found.runs) {
        runs.push({ ...run, from: run.from + start, to: run.to + start });
      }
      for (const [key, classes] of found.letters)
        letters.set(start + Number(key.slice(1)), classes);
    }
    start = end;
  }
  return { runs, letters };
}

/**
 * The words of `start`..`end` a tag hits, as ranges of the made-up positions: one or more per range of the tag. A word
 * with several places (Septuagint) takes a tag only if the tag covers all of them.
 */
function rangesOf(
  tag: ColorTag,
  words: readonly OriginalTagWord[],
  start: number,
  end: number,
): ColorTag["german"] {
  const parts = [
    ...(tag.original ?? []).map(({ verse, from, to }) => (place: OriginalPlace) => {
      return place.verse === verse && from <= place.position && place.position <= to;
    }),
    ...(tag.originalShared ?? []).map((shared) => (place: OriginalPlace) => {
      const { verse, position, occurrence } = shared;
      return (
        place.verse === verse && place.position === position && place.occurrence === occurrence
      );
    }),
  ];
  const covered = (place: OriginalPlace) => parts.some((hits) => hits(place));
  const found: ColorTag["german"] = [];
  for (const hits of parts) {
    let open: ColorTag["german"][number] | undefined;
    for (let i = start; i < end; i++) {
      const word = words[i] as OriginalTagWord;
      if (!word.places.some(hits) || !word.places.every(covered)) continue;
      const position = i - start;
      // a range never crosses a verse of the surface
      if (open && open.to === position - 1 && open.verse === word.verse) open.to = position;
      else {
        open = { verse: word.verse, from: position, to: position };
        found.push(open);
      }
    }
  }
  return found;
}
