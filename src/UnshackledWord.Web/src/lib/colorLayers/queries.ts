import { type QueryClient, queryOptions, useQuery } from "@tanstack/react-query";
import { ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { bibleApi } from "@/lib/bible/api";
import { retryUnlessRateLimited } from "@/lib/queryClient";
import { colorLayerApi, colorLayerKeys } from "./api";
import { colorGroupKeys } from "./groups";
import type { ColorLayer } from "./types";

/** The layers the caller may see; waits for the session, so the answer says which are theirs. */
export function useColorLayers() {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: colorLayerKeys.list(user?.userId ?? null),
    queryFn: ({ signal }) => colorLayerApi.list(signal),
    enabled: status !== "loading",
  });
}

/** One layer; `id` undefined (a broken address) loads nothing. */
export function useColorLayer(id: number | undefined) {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: colorLayerKeys.detail(id ?? 0, user?.userId ?? null),
    queryFn: ({ signal }) => colorLayerApi.get(id as number, signal),
    enabled: status !== "loading" && id !== undefined,
    retry: (count, error) =>
      !(error instanceof ApiError && error.status === 404) && retryUnlessRateLimited(count, error),
  });
}

/** What a layer shows in a chapter; asked for only while a layer is chosen. 404: the layer is gone or hidden. */
export function colorChapterQuery(
  layerId: number | undefined,
  userId: number | null,
  ref: { bookId: number; chapter: number } | null,
  level: number,
) {
  const { bookId = 0, chapter = 0 } = ref ?? {};
  return {
    queryKey: colorLayerKeys.chapter(layerId ?? 0, userId, bookId, chapter, level),
    queryFn: ({ signal }: { signal: AbortSignal }) =>
      colorLayerApi.chapter(layerId as number, bookId, chapter, level, signal),
    retry: (count: number, error: Error) =>
      !(error instanceof ApiError && error.status === 404) && retryUnlessRateLimited(count, error),
  };
}

export function useColorChapter(
  layerId: number | undefined,
  ref: { bookId: number; chapter: number } | null,
  level: number,
) {
  const { status, user } = useAuth();
  return useQuery({
    ...colorChapterQuery(layerId, user?.userId ?? null, ref, level),
    enabled: status !== "loading" && layerId !== undefined && ref !== null,
  });
}

/** After a write: the answer is the layer, everything else about layers is asked again when shown. */
export function keepColorLayer(client: QueryClient, layer: ColorLayer, userId: number | null) {
  client.setQueryData(colorLayerKeys.detail(layer.id, userId), layer);
  void client.invalidateQueries({ queryKey: colorLayerKeys.list(userId) });
  void client.invalidateQueries({ queryKey: colorLayerKeys.chapters });
  void client.invalidateQueries({ queryKey: colorLayerKeys.spans });
  // only the number of rules that use a group can have changed: asked again when a page shows it next
  void client.invalidateQueries({ queryKey: colorGroupKeys.all, refetchType: "none" });
}

/** The lexicon entry of a rule's Strong's number; an entry never changes while the app runs. Not below `colorLayerKeys.all`: a write must not ask for every lemma again. */
export const strongsQuery = (strongs: string) =>
  queryOptions({
    queryKey: ["colorStrongs", strongs],
    queryFn: ({ signal }) => bibleApi.strongsSummary(strongs, signal),
    staleTime: Number.POSITIVE_INFINITY,
    retry: false,
  });
