import { useQuery } from "@tanstack/react-query";
import { useEffect, useMemo, useRef } from "react";
import i18n from "@/i18n";
import type { ChapterRef } from "@/lib/bible/types";
import { readingApi } from "./api";
import { ChapterReadingStore } from "./chapterStore";

/** Reading progress of the open chapter; undefined while off, signed out or not loaded yet. */
export function useChapterReading(
  ref: ChapterRef | null,
  enabled: boolean,
  verses: readonly number[],
) {
  const bookId = ref?.bookId;
  const chapter = ref?.chapter;
  const reload = useRef<() => void>(() => {});
  const onSaveError = useRef<((error: unknown) => void) | undefined>(undefined);
  const store = useMemo(() => {
    if (bookId === undefined || chapter === undefined) return undefined;
    return new ChapterReadingStore({
      save: (change, passId) =>
        readingApi.mark(
          { bookId, chapter },
          { ...change, passId, language: i18n.language.startsWith("en") ? "en" : "de" },
        ),
      onError: (error) => {
        onSaveError.current?.(error);
        reload.current();
      },
    });
  }, [bookId, chapter]);

  const query = useQuery({
    queryKey: ["reading", "chapter", bookId, chapter],
    queryFn: async ({ signal }) => {
      const stamp = store?.editStamp() ?? 0;
      const data = await readingApi.chapter(ref as ChapterRef, signal);
      return { data, stamp };
    },
    enabled: enabled && store !== undefined,
    // the store holds the truth while the chapter is open; a cached answer would miss later ticks
    gcTime: 0,
    staleTime: 0,
  });
  reload.current = () => void query.refetch();

  useEffect(() => store?.setVerses(verses), [store, verses]);
  const answer = query.data;
  useEffect(() => {
    if (store && answer?.data.verses) store.load(answer.data, answer.stamp);
  }, [store, answer]);

  const loaded = enabled && answer?.data.verses !== undefined;
  return useMemo(() => (loaded && store ? { store, onSaveError } : undefined), [loaded, store]);
}

export type ChapterReadingHandle = NonNullable<ReturnType<typeof useChapterReading>>;
