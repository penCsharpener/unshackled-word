import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useMemo, useRef } from "react";
import i18n from "@/i18n";
import { useAuth } from "@/lib/auth/AuthContext";
import type { ChapterRef } from "@/lib/bible/types";
import { readingApi } from "./api";
import { ChapterReadingStore } from "./chapterStore";
import { invalidateReadingTotals, readingKeys } from "./queries";

/**
 * Reading progress of the open chapter; undefined while off, signed out or not loaded yet. Without `passId` it is the
 * active read-through (the reader); with it exactly that one (the overview page).
 */
export function useChapterReading(
  ref: ChapterRef | null,
  enabled: boolean,
  verses: readonly number[],
  passId?: number,
) {
  const client = useQueryClient();
  const userId = useAuth().user?.userId;
  const bookId = ref?.bookId;
  const chapter = ref?.chapter;
  const reload = useRef<() => void>(() => {});
  const onSaveError = useRef<((error: unknown) => void) | undefined>(undefined);
  /** the store on screen; a store that was left may still have saves on the way */
  const shown = useRef<ChapterReadingStore>(undefined);
  // biome-ignore lint/correctness/useExhaustiveDependencies: another user starts with an empty store
  const store = useMemo(() => {
    if (bookId === undefined || chapter === undefined) return undefined;
    const created: ChapterReadingStore = new ChapterReadingStore({
      save: async (change, loadedPassId) => {
        const answer = await readingApi.mark(
          { bookId, chapter },
          {
            ...change,
            passId: passId ?? loadedPassId,
            language: i18n.language.startsWith("en") ? "en" : "de",
          },
        );
        void invalidateReadingTotals(client);
        // left and opened again before the answer: the chapter on screen was loaded without this change
        if (shown.current !== created)
          void client.invalidateQueries({ queryKey: readingKeys.chapters });
        return answer;
      },
      onError: (error) => {
        onSaveError.current?.(error);
        // the read-through may have been finished or deleted on another device
        void invalidateReadingTotals(client);
      },
      reload: () => {
        if (shown.current === created) reload.current();
      },
    });
    return created;
  }, [userId, bookId, chapter, passId, client]);
  useEffect(() => {
    shown.current = store;
    return () => {
      shown.current = undefined;
    };
  }, [store]);

  const query = useQuery({
    queryKey: readingKeys.chapter(userId, bookId, chapter, passId),
    queryFn: async ({ signal }) => {
      const stamp = store?.editStamp() ?? 0;
      const data = await readingApi.chapter(ref as ChapterRef, signal, passId);
      return { data, stamp };
    },
    enabled: enabled && store !== undefined,
    // the store holds the truth while the chapter is open; a cached answer would miss later ticks
    gcTime: 0,
    staleTime: 0,
    // an answer that was refused during a drag must arrive again, even when it is the same
    structuralSharing: false,
  });
  reload.current = () => void query.refetch();

  useEffect(() => store?.setVerses(verses), [store, verses]);
  const answer = query.data;
  useEffect(() => {
    if (store && answer?.data.verses) store.load(answer.data, answer.stamp);
  }, [store, answer]);

  const loaded = enabled && answer?.data.verses !== undefined;
  const reading = useMemo(
    () => (loaded && store ? { store, onSaveError } : undefined),
    [loaded, store],
  );
  return { reading, failed: !loaded && query.isError, retry: reload.current };
}

export type ChapterReadingHandle = NonNullable<ReturnType<typeof useChapterReading>["reading"]>;
