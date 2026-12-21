import { useEffect, useLayoutEffect, useMemo } from "react";
import { useLocation } from "react-router";
import { ActiveVerseStore, verseOfHash } from "@/lib/bible/activeVerse";
import type { ChapterRef } from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";

/**
 * Active verse of the open chapter: the one of a link (`#v5`), otherwise verse 1. An opened word makes its verse active;
 * closing the word keeps it.
 */
export function useActiveVerse(
  chapter: ChapterRef | null,
  verses: readonly number[],
  words: WordSelectionStore,
): ActiveVerseStore {
  const { hash, key } = useLocation();
  // biome-ignore lint/correctness/useExhaustiveDependencies: a new store per chapter; the effect below follows the hash
  const store = useMemo(
    () => new ActiveVerseStore(verseOfHash(hash)),
    [chapter?.bookId, chapter?.chapter],
  );
  useLayoutEffect(() => store.setVerses(verses), [store, verses]);
  // biome-ignore lint/correctness/useExhaustiveDependencies: `key`, so that a second click on the same link counts too
  useLayoutEffect(() => {
    const verse = verseOfHash(hash);
    if (verse !== undefined) store.select(verse);
  }, [store, hash, key]);
  useEffect(() => {
    let last = words.selected()?.key;
    return words.subscribe(() => {
      const open = words.selected();
      if (open && open.key !== last) store.select(open.verse);
      last = open?.key;
    });
  }, [store, words]);
  return store;
}
