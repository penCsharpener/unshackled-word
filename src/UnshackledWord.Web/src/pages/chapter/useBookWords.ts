import { type UseQueryResult, useQueries } from "@tanstack/react-query";
import { useLayoutEffect, useMemo, useState } from "react";
import type { BookWord } from "@/lib/bible/bookLayout";
import { chapterWordsQuery } from "@/lib/bible/queries";
import type { GetWordsOfChapterResponse, VerseWords, WordToken } from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import { groupWordsByVerse } from "@/lib/bible/words";
import { BookTokenStore } from "./BookWordButton";

const toVerses = (response: GetWordsOfChapterResponse) =>
  groupWordsByVerse(response.words, response.revisedVerses);

const combine = (results: UseQueryResult<VerseWords[]>[]) => ({
  chapters: results.map((r) => r.data),
  isError: results.some((r) => r.isError),
  retry: () => {
    for (const r of results) if (r.isError) void r.refetch();
  },
});

export interface BookWordsOptions {
  bookId: number;
  level: number;
  /** The words of the laid out book. */
  words: readonly BookWord[] | undefined;
  /** Word indexes `start` to `end` of the shown part. */
  shown: { start: number; end: number } | undefined;
  /** The active word: its neighbours are loaded too, so that stepping goes on over a chapter end. */
  anchor: number | undefined;
  store: WordSelectionStore;
}

/**
 * Word data (`chapterWords`) of the chapters that are on screen, never of the whole Bible book, tied to the words of the
 * laid out book by verse and position in it (the shown wording, so revised verses match too).
 */
export function useBookWords({ bookId, level, words, shown, anchor, store }: BookWordsOptions) {
  const [tokens] = useState(() => new BookTokenStore());
  const wanted = useMemo(() => {
    const chapters = new Set<number>();
    const add = (index: number) => {
      const chapter = words?.[index]?.chapter;
      if (chapter !== undefined) chapters.add(chapter);
    };
    for (let i = shown?.start ?? 0; i < (shown?.end ?? 0); i++) add(i);
    if (anchor !== undefined) for (const i of [anchor - 1, anchor, anchor + 1]) add(i);
    return [...chapters].sort((a, b) => a - b);
  }, [words, shown, anchor]);
  const loaded = useQueries({
    queries: wanted.map((chapter) => ({
      ...chapterWordsQuery(bookId, chapter, level),
      select: toVerses,
    })),
    combine,
  });

  /** Index of the first word of every verse. */
  const starts = useMemo(() => {
    const map = new Map<string, number>();
    words?.forEach((w, index) => {
      const key = `${w.chapter}:${w.verse}`;
      if (!map.has(key)) map.set(key, index);
    });
    return map;
  }, [words]);

  useLayoutEffect(() => {
    const map = new Map<number, WordToken>();
    const verses: VerseWords[] = [];
    wanted.forEach((chapter, at) => {
      for (const verse of loaded.chapters[at] ?? []) {
        verses.push(verse);
        const start = starts.get(`${chapter}:${verse.verse}`);
        if (start === undefined) continue;
        verse.words.forEach((token, offset) => {
          const word = words?.[start + offset];
          if (word?.verse === verse.verse && word.text === token.text) {
            map.set(start + offset, token);
          }
        });
      }
    });
    tokens.set(map);
    store.setVerses(verses);
  }, [wanted, loaded, starts, words, tokens, store]);

  /** The word data of the loaded chapters on screen. */
  const versesOf = useMemo(() => {
    const map = new Map<number, VerseWords[]>();
    wanted.forEach((chapter, at) => {
      const verses = loaded.chapters[at];
      if (verses) map.set(chapter, verses);
    });
    return map;
  }, [wanted, loaded]);

  return {
    tokens,
    chapters: wanted,
    versesOf,
    starts,
    isError: loaded.isError,
    retry: loaded.retry,
  };
}
