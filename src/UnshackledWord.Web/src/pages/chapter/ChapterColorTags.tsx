import { useCallback, useEffect, useLayoutEffect, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { ColorLayerLegend } from "@/components/ColorLayerLegend";
import { useToast } from "@/components/Toast";
import { ApiError } from "@/lib/api";
import type { VerseWords } from "@/lib/bible/types";
import { setActiveColorLayer } from "@/lib/colorLayers/choice";
import { useColorChapter, useColorLayers } from "@/lib/colorLayers/queries";
import type { ColorTagStore } from "@/lib/colorLayers/store";

/** A layer that was deleted or hidden is switched off, with a note. */
export function useColorLayerGone(gone: boolean) {
  const { t } = useTranslation();
  const toast = useToast();
  useEffect(() => {
    if (!gone) return;
    setActiveColorLayer(undefined);
    toast.show(t("bible.colorTags.gone"), "info", { key: "colorLayerGone" });
  }, [gone, toast, t]);
}

export interface ChapterColorTagsProps {
  layerId: number;
  chapter: { bookId: number; chapter: number } | null;
  level: number;
  verses: readonly VerseWords[] | undefined;
  store: ColorTagStore;
  /** See `ColorLayerLegend`. */
  fewLxxLinks?: boolean;
}

/**
 * The chosen colour layer on the shown chapter (roadmap 0044.5f): loads it, fills the store and shows the legend. A layer
 * that was deleted or hidden is switched off.
 */
export function ChapterColorTags({
  layerId,
  chapter,
  level,
  verses,
  store,
  fewLxxLinks,
}: ChapterColorTagsProps) {
  const layers = useColorLayers();
  const tags = useColorChapter(layerId, chapter, level);
  const layer = layers.data?.find((l) => l.id === layerId);

  const gone =
    (tags.error instanceof ApiError && tags.error.status === 404) ||
    (layers.isSuccess && !layers.isFetching && !layer);
  useColorLayerGone(gone);

  const data = tags.data;
  useLayoutEffect(() => {
    store.set(
      data && layer && verses
        ? { chapter: chapter?.chapter, verses, tags: data.tags, styles: layer.styles }
        : undefined,
    );
  }, [store, chapter?.chapter, data, layer, verses]);
  useLayoutEffect(() => () => store.set(undefined), [store]);

  const used = useMemo(() => {
    const ids = new Set(data?.tags.filter((tag) => tag.german.length).map((tag) => tag.styleId));
    return layer?.styles.filter((style) => ids.has(style.id)) ?? [];
  }, [data, layer]);

  const { refetch: refetchTags } = tags;
  const { refetch: refetchLayers } = layers;
  const retry = useCallback(() => {
    void refetchTags();
    void refetchLayers();
  }, [refetchTags, refetchLayers]);

  return (
    <ColorLayerLegend
      name={layer?.name}
      styles={used}
      status={data && layer ? "ready" : tags.isError || layers.isError ? "error" : "loading"}
      onRetry={retry}
      fewLxxLinks={fewLxxLinks}
    />
  );
}
