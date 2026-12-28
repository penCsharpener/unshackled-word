import { useMemo } from "react";
import { type ColorTagLine, ColorTagLines } from "@/components/ColorTagLines";
import type { ColorLayer, ColorTag } from "@/lib/colorLayers/types";
import { type TaggedChapter, useColorTagWrites } from "@/lib/colorLayers/writes";

export interface WordColorTagsProps {
  lines: readonly ColorTagLine[];
  /** The own layer in use: its tags can be changed. */
  layer: ColorLayer;
  tags: readonly ColorTag[];
  chapter: TaggedChapter | null;
  level: number;
}

/** The tags of a word in an own layer, with "Stil ändern" and "Entfernen" (roadmap 0044.6f). */
export function WordColorTags({ lines, layer, tags, chapter, level }: WordColorTagsProps) {
  const writes = useColorTagWrites(chapter, level);
  const changes = useMemo(
    () => ({
      styles: layer.styles,
      onStyle: (tagId: string, styleId: number) =>
        void writes.restyle(layer.id, Number(tagId.slice(1)), styleId),
      onRemove: (tagId: string) => {
        const tag = tags.find((other) => other.id === tagId);
        if (tag) void writes.remove(layer.id, Number(tagId.slice(1)), tag);
      },
    }),
    [layer, tags, writes],
  );
  return <ColorTagLines lines={lines} changes={changes} />;
}
