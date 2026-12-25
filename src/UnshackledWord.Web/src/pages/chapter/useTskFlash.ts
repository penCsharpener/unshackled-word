import { useQuery } from "@tanstack/react-query";
import { useMemo, useSyncExternalStore } from "react";
import { crossReferenceKey } from "@/components/CrossReferenceList";
import { verseCrossReferenceTextsQuery } from "@/lib/bible/queries";
import { strongsFlashKeys } from "@/lib/bible/tskFlash";
import type { CrossReference } from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";

export interface TskFlashOptions {
  words: WordSelectionStore;
  bookId: number;
  chapter: number;
  level: number;
  /** the references are shown */
  enabled: boolean;
  /** only words of this verse count; absent = of every verse */
  verse?: number;
  referencesByVerse: ReadonlyMap<number, readonly CrossReference[]>;
  /** Where several chapters are on screen: the hovered word must be one of this chapter. */
  owns?: (key: string) => boolean;
}

/**
 * Links that flash because their word is hovered in the verse text, or because their target verses contain the original
 * word of the hovered one. The texts of the verse are shared with the hover card and the pane.
 */
export function useTskFlash({
  words,
  bookId,
  chapter,
  level,
  enabled,
  verse,
  referencesByVerse,
  owns,
}: TskFlashOptions): { verse: number; keys: ReadonlySet<string> } | undefined {
  const hovered = useSyncExternalStore(words.subscribe, () => {
    const open = enabled ? words.hovered() : undefined;
    const ref = open && owns?.(open.key) === false ? undefined : open;
    return verse === undefined || ref?.verse === verse ? ref : undefined;
  });
  const hoveredVerse = hovered?.verse;
  const word = hovered?.word;
  const senseKeys = useMemo(() => word?.senses.map((s) => s.key) ?? [], [word]);
  const texts = useQuery({
    ...verseCrossReferenceTextsQuery(bookId, chapter, hoveredVerse ?? 0, level),
    enabled:
      hoveredVerse !== undefined &&
      senseKeys.length > 0 &&
      (referencesByVerse.get(hoveredVerse)?.length ?? 0) > 0,
  });
  return useMemo(() => {
    if (hoveredVerse === undefined || !word) return undefined;
    const keys = strongsFlashKeys(senseKeys, texts.data?.references, crossReferenceKey);
    for (const r of referencesByVerse.get(hoveredVerse) ?? []) {
      const w = r.word;
      if (r.rating === "hide" || w?.state !== "ok" || w.startPosition === undefined) continue;
      const hit = w.mappedWords
        ? word.position !== undefined &&
          w.mappedWords.some((m) => m.positionInVerse === word.position)
        : word.basePosition !== undefined &&
          word.basePosition >= w.startPosition &&
          word.basePosition <= (w.endPosition ?? w.startPosition);
      if (hit) keys.add(crossReferenceKey(r));
    }
    return keys.size > 0 ? { verse: hoveredVerse, keys } : undefined;
  }, [hoveredVerse, word, senseKeys, texts.data, referencesByVerse]);
}
