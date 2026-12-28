import type { BookPageLayout, BookWord } from "@/lib/bible/bookLayout";
import { confirmedHebrewWordIds } from "@/lib/bible/lxx";
import { type OriginalTagWord, originalPlaces } from "@/lib/colorLayers/originalTags";
import type { ChapterStudy } from "./useVisibleStudy";

/** One original word of the open Bible book on the laid out pages. */
export interface PageOriginalWord {
  id: number;
  lxx: boolean;
  /** Those of its German verse; a chapter whose study is loaded knows better. */
  chapter: number;
  verse: number;
}

/**
 * The original words of the open Bible book (the German words `from`..`to`) in page order (roadmap 0044.9f): their place
 * in the list is their running index on the column surfaces. Additions of the LXX have no links and no tags.
 */
export function pageOriginalWords(
  pages: readonly BookPageLayout[],
  words: readonly BookWord[],
  from: number,
  to: number,
): PageOriginalWord[] {
  const found: PageOriginalWord[] = [];
  for (const page of pages) {
    for (const column of page.columns) {
      for (const line of column.lines) {
        if (line.kind !== "text" || !line.script) continue;
        for (const { id, verse, addition } of line.items) {
          if (id === undefined || addition || !verse) continue;
          if (verse.start < from || verse.start >= to) continue;
          const chapter = words[verse.start]?.chapter ?? 0;
          found.push({ id, lxx: verse.lxx === true, chapter, verse: verse.verse });
        }
      }
    }
  }
  return found;
}

/** Where those words stand in the Grundtext: a Septuagint word where its confirmed Hebrew words stand. */
export function placedOriginalWords(
  words: readonly PageOriginalWord[],
  studies: ReadonlyMap<number, ChapterStudy>,
): OriginalTagWord[] {
  const places = new Map<string, OriginalTagWord>();
  for (const [chapter, study] of studies) {
    const hebrew = originalPlaces(study.originals.values());
    for (const [id, place] of hebrew) {
      places.set(`o${id}`, { chapter, verse: place.verse, places: [place] });
    }
    for (const { verse, units } of study.lxx.values()) {
      for (const word of units.flatMap((unit) => unit.words)) {
        places.set(`l${word.id}`, {
          chapter,
          verse,
          places: confirmedHebrewWordIds(word).flatMap((id) => hebrew.get(id) ?? []),
        });
      }
    }
  }
  return words.map(
    ({ id, lxx, chapter, verse }) =>
      places.get(`${lxx ? "l" : "o"}${id}`) ?? { chapter, verse, places: [] },
  );
}
