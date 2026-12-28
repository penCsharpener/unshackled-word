import { type UseQueryResult, useQueries } from "@tanstack/react-query";
import { memo, useCallback, useLayoutEffect, useMemo } from "react";
import { ColorLayerLegend } from "@/components/ColorLayerLegend";
import { ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import type { VerseWords } from "@/lib/bible/types";
import { colorChapterQuery, useColorLayers } from "@/lib/colorLayers/queries";
import type { BookColorTagStore } from "@/lib/colorLayers/store";
import type { ColorChapter } from "@/lib/colorLayers/types";
import { useColorLayerGone } from "./ChapterColorTags";

const combine = (results: UseQueryResult<ColorChapter>[]) => ({
  data: results.map((r) => r.data),
  error: results.find((r) => r.error)?.error,
  retry: () => {
    for (const r of results) if (r.isError) void r.refetch();
  },
});

export interface BookColorTagsProps {
  layerId: number;
  bookId: number;
  level: number;
  /** The chapters on screen. */
  chapters: readonly number[];
  versesOf: ReadonlyMap<number, VerseWords[]>;
  /** Index of the first word of every verse ("chapter:verse"). */
  starts: ReadonlyMap<string, number>;
  store: BookColorTagStore;
  /** See `ColorLayerLegend`. */
  fewLxxLinks?: boolean;
}

/**
 * The chosen colour layer on the pages of the book (roadmap 0044.7f): loads it for the chapters on screen, fills the store
 * of the column surfaces and is the legend in the page bar.
 */
export const BookColorTags = memo(function BookColorTags({
  layerId,
  bookId,
  level,
  chapters,
  versesOf,
  starts,
  store,
  fewLxxLinks,
}: BookColorTagsProps) {
  const { status: authStatus, user } = useAuth();
  const layers = useColorLayers();
  const { data, error, retry } = useQueries({
    queries: chapters.map((chapter) => ({
      ...colorChapterQuery(layerId, user?.userId ?? null, { bookId, chapter }, level),
      enabled: authStatus !== "loading",
    })),
    combine,
  });
  const layer = layers.data?.find((l) => l.id === layerId);
  useColorLayerGone(
    (error instanceof ApiError && error.status === 404) ||
      (layers.isSuccess && !layers.isFetching && !layer),
  );

  useLayoutEffect(() => {
    store.set(
      chapters.flatMap((chapter, at) => {
        const verses = versesOf.get(chapter);
        const tags = data[at]?.tags;
        if (!layer || !verses || !tags) return [];
        const indexes = verses.flatMap(({ verse, words }) => {
          const start = starts.get(`${chapter}:${verse}`);
          return words.map((_, offset) => (start === undefined ? undefined : start + offset));
        });
        return [{ chapter, verses, tags, styles: layer.styles, indexes }];
      }),
    );
  }, [store, chapters, data, layer, versesOf, starts]);
  useLayoutEffect(() => () => store.set([]), [store]);

  const used = useMemo(() => {
    const ids = new Set(
      data.flatMap((chapter) =>
        (chapter?.tags ?? []).filter((tag) => tag.german.length).map((tag) => tag.styleId),
      ),
    );
    return layer?.styles.filter((style) => ids.has(style.id)) ?? [];
  }, [data, layer]);

  const { refetch: refetchLayers } = layers;
  const retryAll = useCallback(() => {
    retry();
    void refetchLayers();
  }, [retry, refetchLayers]);

  return (
    <ColorLayerLegend
      variant="bar"
      name={layer?.name}
      styles={used}
      status={
        layer && data.every(Boolean) ? "ready" : error || layers.isError ? "error" : "loading"
      }
      onRetry={retryAll}
      fewLxxLinks={fewLxxLinks}
    />
  );
});
