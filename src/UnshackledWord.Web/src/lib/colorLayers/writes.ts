import { useQueryClient } from "@tanstack/react-query";
import { useCallback, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { useToast } from "@/components/Toast";
import { useAuth } from "@/lib/auth/AuthContext";
import { colorLayerApi, colorLayerKeys } from "./api";
import { colorErrorMessage } from "./errors";
import { keepLastStyle } from "./lastStyle";
import { keepColorLayer } from "./queries";
import { rangePositions } from "./selection";
import type { ColorChapter, ColorSpanVerse, ColorTag } from "./types";

export interface TaggedChapter {
  bookId: number;
  chapter: number;
}

/**
 * Creating, changing and removing tags (roadmap 0044.6f). Not tied to the component that asks: the popup closes and the
 * undo of a removal is used after the word detail has changed.
 */
export function useColorTagWrites(ref: TaggedChapter | null, level: number) {
  const { t } = useTranslation();
  const toast = useToast();
  const client = useQueryClient();
  const userId = useAuth().user?.userId ?? null;
  const { bookId = 0, chapter = 0 } = ref ?? {};

  const write = useCallback(
    async (layerId: number, request: () => Promise<ColorChapter>) => {
      try {
        const answer = await request();
        void client.invalidateQueries({ queryKey: colorLayerKeys.spans });
        // other levels and chapters are asked again when shown; this one is in the answer
        void client.invalidateQueries({ queryKey: colorLayerKeys.chapters, refetchType: "none" });
        client.setQueryData(
          colorLayerKeys.chapter(layerId, userId, bookId, chapter, level),
          answer,
        );
        void client.invalidateQueries({ queryKey: colorLayerKeys.list(userId) });
        void client.invalidateQueries({ queryKey: colorLayerKeys.detail(layerId, userId) });
        return true;
      } catch (error) {
        toast.show(colorErrorMessage(error, t("bible.colorTags.failed")), "error");
        return false;
      }
    },
    [client, userId, bookId, chapter, level, toast, t],
  );

  return useMemo(() => {
    const create = (layerId: number, styleId: number, verses: ColorSpanVerse[]) => {
      keepLastStyle(layerId, styleId);
      return write(layerId, () =>
        colorLayerApi.createSpan(layerId, {
          styleId,
          bibleBookId: bookId,
          chapter,
          level,
          verses,
        }),
      );
    };
    /** "Nur hier nicht": leaves out what a rule colours at one shown word. */
    const except = async (layerId: number, ruleId: number, verse: number, position: number) => {
      try {
        const at = { bibleBookId: bookId, chapter, level, verse, position };
        const { occurrences } = await colorLayerApi.ruleWord(layerId, ruleId, at);
        const change = async (one: typeof colorLayerApi.addException) => {
          for (const occurrence of occurrences) {
            keepColorLayer(client, await one(layerId, ruleId, occurrence), userId);
          }
          void client.invalidateQueries({ queryKey: colorLayerKeys.previews });
        };
        await change(colorLayerApi.addException);
        toast.show(t("bible.colorTags.excepted"), "success", {
          action: {
            label: t("colorLayers.undo"),
            onAction: () =>
              void change(colorLayerApi.removeException).catch((error) =>
                toast.show(colorErrorMessage(error, t("bible.colorTags.failed")), "error"),
              ),
          },
        });
      } catch (error) {
        toast.show(colorErrorMessage(error, t("bible.colorTags.failed")), "error");
      }
    };
    return {
      create,
      except,
      restyle: (layerId: number, spanId: number, styleId: number) => {
        keepLastStyle(layerId, styleId);
        return write(layerId, () => colorLayerApi.updateSpan(layerId, spanId, { styleId, level }));
      },
      remove: async (
        layerId: number,
        spanId: number,
        tag: Pick<ColorTag, "styleId" | "german">,
      ) => {
        if (!(await write(layerId, () => colorLayerApi.removeSpan(layerId, spanId, level)))) return;
        // a tag without a German word left cannot be made again from the selection
        if (tag.german.length === 0)
          return void toast.show(t("bible.colorTags.removed"), "success");
        toast.show(t("bible.colorTags.removed"), "success", {
          action: {
            label: t("colorLayers.undo"),
            onAction: () => void create(layerId, tag.styleId, rangePositions(tag.german)),
          },
        });
      },
    };
  }, [write, client, userId, bookId, chapter, level, toast, t]);
}
